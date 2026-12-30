// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace Palma.Android;

[Activity(
    Label = "Palma",
    Theme = "@android:style/Theme.Material.NoActionBar",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity
{
}
