// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Avalonia.Controls;
using Innvt.Framework.Avalonia.Presentation;
using Palma.UI.ViewModels;

namespace Palma.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        InnvtWindowChrome.ApplyForMaterial(this, isSolid: false);
    }

    public MainWindow(PalmaShellViewModel viewModel) : this()
    {
        DataContext = viewModel;
        viewModel.IsDesktopWindowHost = true;
        viewModel.ShowSimulatedTrafficLights = false;
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PalmaShellViewModel.IsSolidGlass))
                InnvtWindowChrome.ApplyForMaterial(this, isSolid: viewModel.IsSolidGlass);
        };
    }
}
