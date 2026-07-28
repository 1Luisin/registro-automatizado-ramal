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
    public async Task CountBindingIsOneWayAndLoadsWithReadOnlyCount()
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
            }
            finally
            {
                application.Shutdown();
            }
        });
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
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WpfUiTestCollection
{
    public const string Name = "WPF UI";
}
