// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Palma.Infrastructure.Storage;
using Palma.UI;

namespace Palma.Android;

[Application]
public sealed class PalmaAndroidApplication : AvaloniaAndroidApplication<PalmaApp>
{
    public PalmaAndroidApplication(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        PalmaSqlCipherRuntime.EnsureInitialized();
        return base.CustomizeAppBuilder(builder).WithInterFont();
    }
}
