// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Palma / Innvt contributors.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Innvt.Framework.Contracts.Crypto;
using Palma.Core.Domain;
using Palma.Core.Services;

namespace Palma.Infrastructure.Storage;

/// <summary>
/// Portable NSA CNSA 2.0 encrypted family-tree &amp; GEDCOM 7.0 archive envelope produced by
/// <see cref="PalmaPqcBackupService"/> using <c>INNVTKE1</c> (<c>ML-KEM-1024 + HKDF-SHA-512 + AES-256-GCM</c>)
/// and detached FIPS 204 <c>ML-DSA-87</c> authenticity signatures (context <c>palma-backup-v1</c>).
/// </summary>
public sealed record PalmaPqcBackupArchive(
    string Schema,
    string EnvelopeFormat,
    string CipherSuite,
    string SignatureContext,
    string ExportAudience,
    bool LivingRelativesScrubbed,
    string CreatedAtUtc,
    string FamilyTitle,
    string CiphertextSha512Hex,
    string EnvelopeBase64,
    string SignatureBase64);

/// <summary>
/// Local-first NSA CNSA 2.0 post-quantum backup &amp; GEDCOM 7.0 export service for Palma.
/// Enforces living-relative privacy scrubbing BEFORE hybrid <c>INNVTKE1</c> encryption, binds archive
/// metadata into AES-256-GCM associated data and <c>ML-DSA-87</c> transcript verification, and zeroes
/// plaintext buffers immediately after sealing or decoding.
/// </summary>
public sealed class PalmaPqcBackupService
{
    public const string ArchiveSchema = "palma.pqc-family-backup.v1";
    public const string EnvelopeFormat = "INNVTKE1";
    public const string CipherSuite = "ML-KEM-1024+HKDF-SHA-512+AES-256-GCM+ML-DSA-87";
    public const string SignatureContext = "palma-backup-v1";

    private static readonly byte[] EnvelopeMagicBytes = "INNVTKE1"u8.ToArray();
    private static readonly byte[] SignatureContextBytes = "palma-backup-v1"u8.ToArray();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IPqcCryptoProvider _crypto;

    public PalmaPqcBackupService(IPqcCryptoProvider? crypto = null)
    {
        _crypto = crypto ?? new BouncyCastlePqcCryptoProvider(preferNativeNet10: true);
    }

    public IPqcCryptoProvider CryptoProvider => _crypto;

    /// <summary>
    /// Exports <paramref name="graph"/> to GEDCOM 7.0 (with living-relative privacy scrubbing enabled
    /// by default), encrypts it inside an <c>INNVTKE1</c> (<c>ML-KEM-1024 + HKDF-SHA-512 + AES-256-GCM</c>)
    /// envelope, computes its SHA-512 digest, and signs the canonical archive transcript with FIPS 204
    /// <c>ML-DSA-87</c> under context <c>palma-backup-v1</c>.
    /// </summary>
    public PalmaPqcBackupArchive CreateEncryptedBackup(
        FamilyTreeGraph graph,
        ReadOnlySpan<byte> recipientMlKem1024PublicKey,
        ReadOnlySpan<byte> signerMlDsa87PrivateKey,
        VisibilityCircle exportAudience = VisibilityCircle.ExtendedFamily,
        bool scrubLivingRelatives = true,
        DateTimeOffset? createdAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var gedcomText = Gedcom7Serializer.ExportGedcom7(graph, exportAudience, scrubLivingRelatives);
        var timestamp = (createdAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("O");
        var audienceName = exportAudience.ToString();
        var aad = BuildAssociatedData(ArchiveSchema, SignatureContext, audienceName, scrubLivingRelatives, timestamp, graph.FamilyTitle);

        var plaintextBytes = Encoding.UTF8.GetBytes(gedcomText);
        byte[] envelope;
        try
        {
            envelope = _crypto.SealHybridEnvelope(recipientMlKem1024PublicKey, plaintextBytes, aad);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintextBytes);
        }

        var sha512 = _crypto.HashSha512(envelope);
        var sha512Hex = Convert.ToHexStringLower(sha512);
        var transcript = BuildSigningTranscript(aad, envelope);
        var signature = _crypto.Sign(
            InnvtPqcSignatureAlgorithm.MlDsa87,
            signerMlDsa87PrivateKey,
            transcript,
            SignatureContextBytes);

        return new PalmaPqcBackupArchive(
            Schema: ArchiveSchema,
            EnvelopeFormat: EnvelopeFormat,
            CipherSuite: CipherSuite,
            SignatureContext: SignatureContext,
            ExportAudience: audienceName,
            LivingRelativesScrubbed: scrubLivingRelatives,
            CreatedAtUtc: timestamp,
            FamilyTitle: graph.FamilyTitle,
            CiphertextSha512Hex: sha512Hex,
            EnvelopeBase64: Convert.ToBase64String(envelope),
            SignatureBase64: Convert.ToBase64String(signature));
    }

    /// <summary>
    /// Verifies archive schema, <c>INNVTKE1</c> magic header, SHA-512 ciphertext integrity digest,
    /// and FIPS 204 <c>ML-DSA-87</c> signature (context <c>palma-backup-v1</c>) fail-closed BEFORE
    /// decapsulating &amp; decrypting the family-tree GEDCOM 7.0 payload.
    /// </summary>
    public bool TryOpenAndVerifyBackup(
        PalmaPqcBackupArchive archive,
        ReadOnlySpan<byte> recipientMlKem1024PrivateKey,
        ReadOnlySpan<byte> signerMlDsa87PublicKey,
        out FamilyTreeGraph? graph,
        out string? gedcom7Text,
        out string failureReason)
    {
        ArgumentNullException.ThrowIfNull(archive);
        graph = null;
        gedcom7Text = null;

        if (!string.Equals(archive.Schema, ArchiveSchema, StringComparison.Ordinal))
        {
            failureReason = "unsupported_schema";
            return false;
        }

        if (!string.Equals(archive.EnvelopeFormat, EnvelopeFormat, StringComparison.Ordinal))
        {
            failureReason = "unsupported_envelope_format";
            return false;
        }

        if (!string.Equals(archive.SignatureContext, SignatureContext, StringComparison.Ordinal))
        {
            failureReason = "signature_context_mismatch";
            return false;
        }

        byte[] envelope;
        byte[] signature;
        byte[] declaredSha512;
        try
        {
            envelope = Convert.FromBase64String(archive.EnvelopeBase64);
            signature = Convert.FromBase64String(archive.SignatureBase64);
            declaredSha512 = Convert.FromHexString(archive.CiphertextSha512Hex);
        }
        catch (FormatException)
        {
            failureReason = "malformed_encoding";
            return false;
        }

        if (envelope.Length < InnvtPqcConstants.HybridEnvelopeHeaderBytes ||
            !envelope.AsSpan(0, EnvelopeMagicBytes.Length).SequenceEqual(EnvelopeMagicBytes))
        {
            failureReason = "invalid_envelope_magic";
            return false;
        }

        var actualSha512 = _crypto.HashSha512(envelope);
        if (declaredSha512.Length != actualSha512.Length ||
            !CryptographicOperations.FixedTimeEquals(actualSha512, declaredSha512))
        {
            failureReason = "ciphertext_sha512_mismatch";
            return false;
        }

        var aad = BuildAssociatedData(
            archive.Schema,
            archive.SignatureContext,
            archive.ExportAudience,
            archive.LivingRelativesScrubbed,
            archive.CreatedAtUtc,
            archive.FamilyTitle);
        var transcript = BuildSigningTranscript(aad, envelope);

        // Fail-closed authenticity check BEFORE attempting ML-KEM-1024 decapsulation or AES-256-GCM decryption.
        if (!_crypto.Verify(
                InnvtPqcSignatureAlgorithm.MlDsa87,
                signerMlDsa87PublicKey,
                transcript,
                signature,
                SignatureContextBytes))
        {
            failureReason = "mldsa87_signature_invalid";
            return false;
        }

        if (!_crypto.TryOpenHybridEnvelope(recipientMlKem1024PrivateKey, envelope, aad, out var plaintextBytes))
        {
            failureReason = "innvtke1_envelope_open_failed";
            return false;
        }

        try
        {
            var decodedGedcom = Encoding.UTF8.GetString(plaintextBytes);
            graph = Gedcom7Serializer.ImportGedcom7(decodedGedcom);
            gedcom7Text = decodedGedcom;
            failureReason = string.Empty;
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintextBytes);
        }
    }

    public static string SerializeArchive(PalmaPqcBackupArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        return JsonSerializer.Serialize(archive, JsonOptions);
    }

    public static PalmaPqcBackupArchive DeserializeArchive(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<PalmaPqcBackupArchive>(json, JsonOptions)
            ?? throw new InvalidDataException("Deserialized Palma PQC backup archive was null.");
    }

    private static byte[] BuildAssociatedData(
        string schema,
        string signatureContext,
        string exportAudience,
        bool livingRelativesScrubbed,
        string createdAtUtc,
        string familyTitle)
    {
        var fields = new[]
        {
            schema,
            signatureContext,
            exportAudience,
            livingRelativesScrubbed ? "scrub=1" : "scrub=0",
            createdAtUtc,
            familyTitle,
        };

        var totalBytes = 0;
        var encodedFields = new byte[fields.Length][];
        for (var i = 0; i < fields.Length; i++)
        {
            encodedFields[i] = Encoding.UTF8.GetBytes(fields[i] ?? string.Empty);
            totalBytes += sizeof(int) + encodedFields[i].Length;
        }

        var buffer = new byte[totalBytes];
        var offset = 0;
        foreach (var field in encodedFields)
        {
            BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(offset, sizeof(int)), field.Length);
            offset += sizeof(int);
            field.CopyTo(buffer, offset);
            offset += field.Length;
        }

        return buffer;
    }

    private static byte[] BuildSigningTranscript(byte[] aad, byte[] envelope)
    {
        var transcript = new byte[sizeof(int) + aad.Length + sizeof(int) + envelope.Length];
        var offset = 0;
        BinaryPrimitives.WriteInt32BigEndian(transcript.AsSpan(offset, sizeof(int)), aad.Length);
        offset += sizeof(int);
        aad.CopyTo(transcript, offset);
        offset += aad.Length;
        BinaryPrimitives.WriteInt32BigEndian(transcript.AsSpan(offset, sizeof(int)), envelope.Length);
        offset += sizeof(int);
        envelope.CopyTo(transcript, offset);
        return transcript;
    }
}
