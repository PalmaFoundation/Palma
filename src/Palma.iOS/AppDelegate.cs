// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Avalonia;
using Avalonia.iOS;
using Foundation;
using Palma.UI;

namespace Palma.iOS;

[Register("AppDelegate")]
public sealed class AppDelegate : AvaloniaAppDelegate<PalmaApp>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        SQLitePCL.raw.InstallAndFreezeProvider(new SQLitePCL.SQLite3Provider_internal());
        return base.CustomizeAppBuilder(builder).WithInterFont();
    }
}
