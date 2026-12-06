using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

internal sealed class WeatherCityDialog : Window
{
    private readonly TextBox query = new TextBox { MaxLength = 80, MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button search = new Button { Content = "搜索", Width = 68, MinHeight = 32, IsDefault = true };
    private readonly ListBox results = new ListBox { DisplayMemberPath = "Label", MinHeight = 172 };
    private readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
    private readonly Button select = new Button { Content = "使用此城市", MinWidth = 95, MinHeight = 31, IsEnabled = false };
    private readonly WeatherProvider provider;
    private CancellationTokenSource request;

    public WeatherCity SelectedCity { get; private set; }

    public WeatherCityDialog(WeatherCity current, WeatherProvider provider)
    {
        this.provider = provider;
        Title = "设置天气城市 · " + WeatherService.ProviderName(provider);
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontSize = 14;

        var root = new StackPanel { Margin = new Thickness(18) };
        var searchRow = new DockPanel();
        search.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(search, Dock.Right);
        searchRow.Children.Add(search);
        searchRow.Children.Add(query);
        AutomationProperties.SetName(query, "城市名称");
        string prompt = provider == WeatherProvider.Nmc ? "输入城市或区县名称" : "输入城市名或邮编";
        root.Children.Add(new TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 7) });
        root.Children.Add(searchRow);
        root.Children.Add(status);
        root.Children.Add(results);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var close = new Button { Content = "取消", IsCancel = true, Width = 72, MinHeight = 31, Margin = new Thickness(8, 0, 0, 0) };
        buttons.Children.Add(select);
        buttons.Children.Add(close);
        root.Children.Add(buttons);
        Content = root;

        status.Text = "当前城市 · " + current.Label;
        query.Text = current.Name;
        Loaded += (sender, args) => { query.Focus(); query.SelectAll(); };
        search.Click += async (sender, args) => await SearchCities();
        results.SelectionChanged += (sender, args) => select.IsEnabled = results.SelectedItem != null;
        results.MouseDoubleClick += (sender, args) => AcceptCity();
        select.Click += (sender, args) => AcceptCity();
        Closed += (sender, args) =>
        {
            if (request != null)
            {
                request.Cancel();
                request = null;
            }
        };
    }

    private async Task SearchCities()
    {
        string name = query.Text.Trim().Replace('，', ',');
        if (name.Length < 2)
        {
            status.Text = "请输入至少两个字符。";
            return;
        }

        if (request != null)
            request.Cancel();
        var active = new CancellationTokenSource();
        request = active;
        search.IsEnabled = false;
        results.ItemsSource = null;
        status.Text = "正在搜索…";

        try
        {
            WeatherCity[] cities = await WeatherService.FindCitiesAsync(name, provider, active.Token);
            if (request == active)
            {
                results.ItemsSource = cities;
                if (cities.Length > 0)
                    results.SelectedIndex = 0;
                string notFound = provider == WeatherProvider.Nmc ? "未找到站点，可试试区县名或拼音。" : "未找到城市，可试试拼音或邮编。";
                status.Text = cities.Length > 0 ? "请选择城市。" : notFound;
            }
        }
        catch (Exception error)
        {
            if (!WeatherService.IsRequestFailure(error))
                throw;
            if (request == active)
                status.Text = "搜索暂不可用，请稍后重试。";
        }
        finally
        {
            if (request == active)
            {
                request = null;
                search.IsEnabled = true;
            }
            active.Dispose();
        }
    }

    private void AcceptCity()
    {
        SelectedCity = results.SelectedItem as WeatherCity;
        if (SelectedCity != null)
            DialogResult = true;
    }
}
