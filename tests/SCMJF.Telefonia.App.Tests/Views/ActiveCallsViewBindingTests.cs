using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using SCMJF.Telefonia.App.Behaviors;
using SCMJF.Telefonia.App.Controls;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Tests.Fakes;
using SCMJF.Telefonia.App.ViewModels;
using SCMJF.Telefonia.App.Views;

namespace SCMJF.Telefonia.App.Tests.Views;

[Collection(WpfUiTestCollection.Name)]
public sealed class ActiveCallsViewBindingTests
{
    [Fact]
    public async Task DisplayBindingsAndNativeWindowLifecycleBehaveCorrectly()
    {
        await RunInStaAsync(() =>
        {
            var application = CreateApplication();
            try
            {
                var view = new ActiveCallsView
                {
                    DataContext = new ActiveCallsBindingContext(),
                    Width = 1080,
                    Height = 760
                };

                view.Measure(new Size(1080, 760));
                view.Arrange(new Rect(0, 0, 1080, 760));
                view.UpdateLayout();

                var countText = Assert.IsType<TextBlock>(view.FindName("ActiveCallCountText"));
                var countRun = Assert.IsType<Run>(countText.Inlines.FirstInline);
                var binding = Assert.IsType<Binding>(
                    BindingOperations.GetBinding(countRun, Run.TextProperty));

                Assert.Equal("Calls.Count", binding.Path?.Path);
                Assert.Equal(BindingMode.OneWay, binding.Mode);
                Assert.Equal("0", countRun.Text);

                var diagnostics = new DiagnosticsView
                {
                    DataContext = new DiagnosticsBindingContext(),
                    Width = 1080,
                    Height = 760
                };

                diagnostics.Measure(new Size(1080, 760));
                diagnostics.Arrange(new Rect(0, 0, 1080, 760));
                diagnostics.UpdateLayout();

                AssertReadOnlyTextBinding(
                    diagnostics,
                    "DatabasePathTextBox",
                    "DatabasePath",
                    @"C:\SCMJF\telefonia.db");
                AssertReadOnlyTextBinding(
                    diagnostics,
                    "LogPathTextBox",
                    "LogPath",
                    @"C:\SCMJF\logs");

                var expectedBackground = Assert.IsAssignableFrom<System.Windows.Media.Brush>(
                    application.FindResource("AppBackgroundBrush"));
                AssertDialogUsesTheme(
                    new CredentialWindow("Yealink STJF-2199"),
                    expectedBackground);
                AssertDialogUsesTheme(
                    new CallDetailsWindow(CreateCallDetails()),
                    expectedBackground);
                var postCallViewModel = new PostCallFormViewModel(
                    new PostCallContext(
                        Guid.NewGuid(), "Arthur", "2197", "STJF-2199", "Yealink",
                        "Recebida", new DateTime(2026, 12, 3, 10, 0, 0),
                        new DateTime(2026, 12, 3, 10, 5, 0)),
                    new PostCallFormOptions(
                        ["19033"],
                        ["12 - Tecnologia"],
                        [new PostCallLocalityOption(408, "Sala da Tecnologia", 12)]),
                    new FakeTelefoniaFacade(),
                    () => { });
                var postCallWindow = new PostCallFormWindow { DataContext = postCallViewModel };
                AssertDialogUsesTheme(postCallWindow, expectedBackground);
                var remoteAccessPanel = Assert.IsType<StackPanel>(postCallWindow.FindName("RemoteAccessPanel"));
                var remoteVisibilityBinding = Assert.IsType<Binding>(
                    BindingOperations.GetBinding(remoteAccessPanel, UIElement.VisibilityProperty));
                Assert.Equal("IsRemoteAssistance", remoteVisibilityBinding.Path?.Path);
                Assert.False(postCallViewModel.IsRemoteAssistance);
                postCallViewModel.AttendanceType = AttendanceTypeOptions.Vnc;
                Assert.True(postCallViewModel.IsRemoteAssistance);
                AssertIconGlyphRendering(application);
                AssertDatePickerTextAreaIsTransparent(application);
                AssertSmoothScrollingResources(application);
                AssertSubtleBorders(application);
                AssertNavigationSelectionHasNoWhiteRail(application);
                AssertFluentWindowMotion();
                AssertPopupCompactLayout();
                AssertNativeCloseHidesWindow();
            }
            finally
            {
                application.Shutdown();
            }
        });
    }

    private static void AssertNativeCloseHidesWindow()
    {
        using var viewModel = new MainViewModel([new LifecyclePage()]);
        var window = new MainWindow(viewModel)
        {
            ShowActivated = false,
            Opacity = 0
        };
        var closed = false;
        window.Closed += (_, _) => closed = true;

        try
        {
            window.Show();
            window.Dispatcher.Invoke(
                () => { },
                System.Windows.Threading.DispatcherPriority.Loaded);
            var originalHandle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            Assert.IsType<TransitioningContentControl>(window.FindName("PageTransition"));
            Assert.True(WindowMotion.GetIsEnabled(window));

            window.Close();
            PumpDispatcher(TimeSpan.FromMilliseconds(220));

            Assert.False(window.IsVisible);
            Assert.False(closed);
            Assert.False(window.Dispatcher.HasShutdownStarted);
            Assert.NotEqual(IntPtr.Zero, originalHandle);
            Assert.Equal(
                originalHandle,
                new System.Windows.Interop.WindowInteropHelper(window).Handle);

            window.Show();
            Assert.True(window.IsVisible);
        }
        finally
        {
            window.PrepareForApplicationExit();
            window.Close();
            PumpDispatcher(TimeSpan.FromMilliseconds(220));
        }

        Assert.True(closed);
    }

    private static void AssertFluentWindowMotion()
    {
        var content = new Border();
        var window = new Window
        {
            Content = content,
            Width = 360,
            Height = 240,
            ShowActivated = false,
            ShowInTaskbar = false
        };
        WindowMotion.SetIsEnabled(window, true);
        var closed = false;
        window.Closed += (_, _) => closed = true;

        window.Show();
        window.Dispatcher.Invoke(
            () => { },
            System.Windows.Threading.DispatcherPriority.Loaded);
        Assert.True(WindowMotion.GetIsEnabled(window));

        if (SystemParameters.ClientAreaAnimation)
        {
            var scale = Assert.IsType<System.Windows.Media.ScaleTransform>(content.RenderTransform);
            PumpDispatcher(TimeSpan.FromMilliseconds(240));
            Assert.Equal(1, window.Opacity, 2);
            Assert.Equal(1, scale.ScaleX, 2);
            Assert.Equal(1, scale.ScaleY, 2);

            window.Close();
            Assert.True(window.IsVisible);
            Assert.False(closed);
            PumpDispatcher(TimeSpan.FromMilliseconds(190));
        }
        else
        {
            window.Close();
        }

        Assert.True(closed);
    }

    private static void AssertDialogUsesTheme(
        Window window,
        System.Windows.Media.Brush expectedBackground)
    {
        var root = Assert.IsType<Border>(window.Content);

        Assert.Same(expectedBackground, window.Background);
        Assert.Same(expectedBackground, root.Background);
        Assert.Equal(new Thickness(0), root.BorderThickness);
        Assert.True(root.SnapsToDevicePixels);
        Assert.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);
        Assert.False(window.ShowInTaskbar);
        Assert.True(WindowMotion.GetIsEnabled(window));
    }

    private static void PumpDispatcher(TimeSpan duration)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer(
            System.Windows.Threading.DispatcherPriority.Background)
        {
            Interval = duration
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static void AssertIconGlyphRendering(Application application)
    {
        var glyph = new TextBlock
        {
            Style = Assert.IsType<Style>(application.FindResource("IconGlyphStyle")),
            Text = ""
        };

        Assert.Equal("Segoe MDL2 Assets", glyph.FontFamily.Source);
        Assert.Equal(System.Windows.Media.TextRenderingMode.Grayscale,
            System.Windows.Media.TextOptions.GetTextRenderingMode(glyph));
        Assert.Equal(System.Windows.Media.TextFormattingMode.Display,
            System.Windows.Media.TextOptions.GetTextFormattingMode(glyph));
        Assert.Equal(System.Windows.Media.TextHintingMode.Fixed,
            System.Windows.Media.TextOptions.GetTextHintingMode(glyph));
        Assert.True(glyph.UseLayoutRounding);
        Assert.True(glyph.SnapsToDevicePixels);
        Assert.Equal(TextWrapping.NoWrap, glyph.TextWrapping);
    }

    private static void AssertDatePickerTextAreaIsTransparent(Application application)
    {
        var datePicker = new DatePicker
        {
            Style = Assert.IsType<Style>(application.FindResource(typeof(DatePicker))),
            SelectedDate = new DateTime(2026, 7, 28),
            Width = 160,
            Height = 40
        };

        datePicker.Measure(new Size(160, 40));
        datePicker.Arrange(new Rect(0, 0, 160, 40));
        datePicker.ApplyTemplate();
        datePicker.UpdateLayout();

        var textBox = Assert.IsType<DatePickerTextBox>(
            datePicker.Template.FindName("PART_TextBox", datePicker));
        textBox.ApplyTemplate();

        Assert.Equal(new Thickness(0), textBox.BorderThickness);
        Assert.Equal(0, Assert.IsType<System.Windows.Media.SolidColorBrush>(
            textBox.Background).Color.A);

        var contentHost = Assert.IsType<ScrollViewer>(
            textBox.Template.FindName("PART_ContentHost", textBox));
        Assert.Equal(new Thickness(0), contentHost.BorderThickness);
        Assert.Equal(0, Assert.IsType<System.Windows.Media.SolidColorBrush>(
            contentHost.Background).Color.A);
    }

    private static void AssertSmoothScrollingResources(Application application)
    {
        var scrollViewer = new ScrollViewer
        {
            Style = Assert.IsType<Style>(application.FindResource(typeof(ScrollViewer)))
        };

        Assert.True(SmoothScrollBehavior.GetIsEnabled(scrollViewer));
        Assert.Equal(PanningMode.Both, scrollViewer.PanningMode);
        Assert.Equal(0.0015d, scrollViewer.PanningDeceleration, 4);
        Assert.Equal(1d, scrollViewer.PanningRatio);
        Assert.False(scrollViewer.IsDeferredScrollingEnabled);

        var listBox = new ListBox
        {
            Style = Assert.IsType<Style>(application.FindResource(typeof(ListBox)))
        };
        Assert.True(ScrollViewer.GetCanContentScroll(listBox));
        Assert.True(VirtualizingPanel.GetIsVirtualizing(listBox));
        Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(listBox));
        Assert.Equal(ScrollUnit.Pixel, VirtualizingPanel.GetScrollUnit(listBox));

        var dataGrid = new DataGrid
        {
            Style = Assert.IsType<Style>(application.FindResource(typeof(DataGrid)))
        };
        Assert.True(ScrollViewer.GetCanContentScroll(dataGrid));
        Assert.True(VirtualizingPanel.GetIsVirtualizing(dataGrid));
        Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(dataGrid));
        Assert.Equal(ScrollUnit.Pixel, VirtualizingPanel.GetScrollUnit(dataGrid));

        var comboBox = new ComboBox
        {
            Style = Assert.IsType<Style>(application.FindResource(typeof(ComboBox)))
        };
        Assert.True(ScrollViewer.GetCanContentScroll(comboBox));
        Assert.True(VirtualizingPanel.GetIsVirtualizing(comboBox));
        Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(comboBox));
        Assert.Equal(ScrollUnit.Pixel, VirtualizingPanel.GetScrollUnit(comboBox));
    }

    private static void AssertSubtleBorders(Application application)
    {
        var themeService = new ThemeService();
        themeService.Apply("Escuro");
        var darkBorderBrush = Assert.IsType<System.Windows.Media.SolidColorBrush>(
            application.FindResource("BorderBrush"));
        Assert.Equal(
            System.Windows.Media.Color.FromRgb(0x34, 0x46, 0x52),
            darkBorderBrush.Color);

        themeService.Apply("Claro");
        var borderBrush = Assert.IsType<System.Windows.Media.SolidColorBrush>(
            application.FindResource("BorderBrush"));
        Assert.Equal(
            System.Windows.Media.Color.FromRgb(0xCB, 0xD4, 0xDA),
            borderBrush.Color);

        var row = new DataGridRow
        {
            Style = Assert.IsType<Style>(application.FindResource(typeof(DataGridRow)))
        };
        Assert.Equal(new Thickness(0), row.BorderThickness);

        var button = new Button
        {
            Style = Assert.IsType<Style>(application.FindResource(typeof(Button)))
        };
        button.ApplyTemplate();
        var focusRing = Assert.IsType<Border>(button.Template.FindName("FocusRing", button));
        Assert.Equal(new Thickness(1), focusRing.BorderThickness);
        Assert.Null(button.Template.FindName("InteractionOverlay", button));

        var navigationFocus = Assert.IsType<Style>(
            application.FindResource("NavigationKeyboardFocusStyle"));
        var templateSetter = Assert.Single(
            navigationFocus.Setters.OfType<Setter>(),
            setter => setter.Property == Control.TemplateProperty);
        var template = Assert.IsType<ControlTemplate>(templateSetter.Value);
        var focusBorder = Assert.IsType<Border>(template.LoadContent());
        Assert.Equal(new Thickness(1), focusBorder.BorderThickness);
    }

    private static void AssertNavigationSelectionHasNoWhiteRail(Application application)
    {
        var button = new Button
        {
            Style = Assert.IsType<Style>(application.FindResource("NavigationButtonStyle"))
        };
        button.ApplyTemplate();

        Assert.Null(button.Template.FindName("SelectionRail", button));
        Assert.Null(button.Template.FindName("PressedOverlay", button));
    }

    private static void AssertPopupCompactLayout()
    {
        using var viewModel = new IncomingCallPopupViewModel(
            TestModels.ActiveCall(
                canAnswer: false,
                canReject: false,
                canEnd: true,
                status: "Em andamento",
                canHold: true),
            new FakeTelefoniaFacade(),
            () => { },
            () => { });
        var window = new IncomingCallPopupWindow
        {
            DataContext = viewModel,
            ShowActivated = false,
            Opacity = 0
        };
        try
        {
            window.Show();
            window.Dispatcher.Invoke(
                () => { },
                System.Windows.Threading.DispatcherPriority.Loaded);
            window.UpdateLayout();

            Assert.True(window.Topmost);
            Assert.False(window.ShowInTaskbar);
            Assert.True(viewModel.IsCompact);
            Assert.Equal(360, window.Width);
            var frame = Assert.IsType<Border>(window.FindName("PopupFrame"));
            Assert.Equal(new Thickness(1), frame.BorderThickness);
            Assert.Equal(new CornerRadius(14), frame.CornerRadius);
            Assert.True(frame.SnapsToDevicePixels);
            Assert.Equal(Visibility.Visible, Assert.IsType<Grid>(window.FindName("CompactLayout")).Visibility);
            Assert.Equal(Visibility.Collapsed, Assert.IsType<Grid>(window.FindName("ExpandedLayout")).Visibility);

            viewModel.ExpandCommand.Execute(null);
            window.UpdateLayout();

            Assert.False(viewModel.IsCompact);
            Assert.Equal(448, window.Width);
            Assert.Equal(Visibility.Collapsed, Assert.IsType<Grid>(window.FindName("CompactLayout")).Visibility);
            Assert.Equal(Visibility.Visible, Assert.IsType<Grid>(window.FindName("ExpandedLayout")).Visibility);
        }
        finally
        {
            window.Close();
            PumpDispatcher(TimeSpan.FromMilliseconds(190));
        }
    }

    private static CallDetailsModel CreateCallDetails()
    {
        var started = new DateTime(2026, 7, 28, 10, 24, 8);
        var summary = new CallListItem(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Yealink STJF-2199",
            started,
            "Recebida",
            "Arthur",
            "2197",
            "STJF-2199",
            "Tocando",
            TimeSpan.Zero,
            TimeSpan.Zero,
            TimeSpan.Zero,
            false);

        return new CallDetailsModel(
            summary,
            "805E0C22913E",
            "172.18.93.168",
            "sip:STJF-2199@172.18.93.168",
            "sip:2197@172.18.2.6",
            null,
            null,
            TimeSpan.Zero,
            TimeSpan.Zero,
            [],
            []);
    }

    private static void AssertReadOnlyTextBinding(
        FrameworkElement view,
        string elementName,
        string expectedPath,
        string expectedText)
    {
        var textBox = Assert.IsType<TextBox>(view.FindName(elementName));
        var binding = Assert.IsType<Binding>(
            BindingOperations.GetBinding(textBox, TextBox.TextProperty));

        Assert.True(textBox.IsReadOnly);
        Assert.Equal(expectedPath, binding.Path?.Path);
        Assert.Equal(BindingMode.OneWay, binding.Mode);
        Assert.Equal(expectedText, textBox.Text);
    }

    private static Application CreateApplication()
    {
        var application = new Application
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown
        };

        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(
                "pack://application:,,,/SCMJF.Telefonia;component/Themes/Colors.xaml",
                UriKind.Absolute)
        });
        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(
                "pack://application:,,,/SCMJF.Telefonia;component/Themes/Styles.xaml",
                UriKind.Absolute)
        });
        application.Resources["BooleanToVisibilityConverter"] = new BooleanToVisibilityConverter();
        application.Resources["DurationDisplayConverter"] = new DurationDisplayConverter();

        return application;
    }

    private static async Task RunInStaAsync(Action action)
    {
        var completion = new TaskCompletionSource<object?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                action();
                completion.TrySetResult(null);
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        })
        {
            IsBackground = true,
            Name = "ActiveCallsViewBindingTests.STA"
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        await completion.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }

    private sealed class ActiveCallsBindingContext
    {
        public ObservableCollection<object> Calls { get; } = [];

        public bool IsBusy => false;

        public string? StatusMessage => null;

        public string? ErrorMessage => null;
    }

    private sealed class DiagnosticsBindingContext
    {
        public string ListenerStatus => "Ativo";

        public string LocalIpAddresses => "172.18.2.6";

        public string IntegrityStatus => "Verificado";

        public string DatabasePath => @"C:\SCMJF\telefonia.db";

        public string LogPath => @"C:\SCMJF\logs";

        public IReadOnlyList<string> SimulationEvents { get; } = [];

        public ObservableCollection<object> RawEvents { get; } = [];

        public ObservableCollection<object> CommandAudits { get; } = [];

        public bool UnknownOnly { get; set; }

        public bool IsBusy => false;

        public string? StatusMessage => null;

        public string? ErrorMessage => null;
    }

    private sealed class LifecyclePage : PageViewModel
    {
        public override string Title => "Teste";

        public override Task RefreshAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WpfUiTestCollection
{
    public const string Name = "WPF UI";
}
