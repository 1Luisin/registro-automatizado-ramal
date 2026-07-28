using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.App.Views;

namespace SCMJF.Telefonia.App.Tests.Views;

[Collection(WpfUiTestCollection.Name)]
public sealed class ActiveCallsViewBindingTests
{
    [Fact]
    public async Task DisplayBindingsAreOneWayAndLoadWithReadOnlyProperties()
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
            }
            finally
            {
                application.Shutdown();
            }
        });
    }

    private static void AssertDialogUsesTheme(
        Window window,
        System.Windows.Media.Brush expectedBackground)
    {
        var root = Assert.IsType<Grid>(window.Content);

        Assert.Same(expectedBackground, window.Background);
        Assert.Same(expectedBackground, root.Background);
        Assert.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);
        Assert.False(window.ShowInTaskbar);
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
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WpfUiTestCollection
{
    public const string Name = "WPF UI";
}
