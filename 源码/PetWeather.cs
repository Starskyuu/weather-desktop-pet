using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed partial class PetWindow
{
    private static readonly TimeSpan OpenMeteoInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan NmcInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan NmcMenuRefreshInterval = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ChinaTimeOffset = TimeSpan.FromHours(8);
    private readonly PetPreferences preferences = PetPreferences.Load();
    private readonly DispatcherTimer weatherTimer = new DispatcherTimer();
    private readonly MenuItem manualMenu = new MenuItem { Header = "自定义样式" };
    private readonly MenuItem weatherMenu = new MenuItem { Header = "天气模式" };
    private readonly MenuItem followItem = new MenuItem { Header = "跟随实时天气", IsCheckable = true };
    private readonly MenuItem weatherStatus = new MenuItem { IsEnabled = false };
    private readonly MenuItem checkStatus = new MenuItem { IsEnabled = false, Visibility = Visibility.Collapsed };
    private readonly MenuItem refreshItem = new MenuItem { Header = "立即刷新" };
    private readonly MenuItem providerMenu = new MenuItem();
    private readonly MenuItem sourceItem = new MenuItem();
    private CancellationTokenSource weatherRequest;
    private WeatherReading lastReading;
    private DateTimeOffset? lastCheckedAt;

    private void InitializeWeatherMenu(ContextMenu menu)
    {
        for (int i = 0; i < WeatherStyles.Names.Length; i++)
        {
            var style = (WeatherStyle)i;
            var item = new MenuItem { Header = WeatherStyles.Name(style), Tag = style, IsCheckable = true };
            item.Click += (sender, args) => SelectManualStyle(style);
            manualMenu.Items.Add(item);
        }

        followItem.Click += async (sender, args) =>
        {
            if (!followItem.IsChecked)
            {
                SelectManualStyle(preferences.ManualStyle);
                return;
            }

            preferences.FollowWeather = true;
            preferences.Save();
            UpdateModeChecks();
            if (lastReading != null && lastReading.Style.HasValue)
                surface.SetStyle(lastReading.Style.Value);
            weatherTimer.Start();
            await RefreshWeather();
        };

        var cityItem = new MenuItem { Header = "设置天气城市…" };
        cityItem.Click += async (sender, args) =>
        {
            var dialog = new WeatherCityDialog(preferences.ActiveCity ?? preferences.City, preferences.Provider) { Owner = this };
            if (dialog.ShowDialog() != true)
                return;

            preferences.SelectCity(dialog.SelectedCity);
            preferences.Save();
            ResetWeatherReading();
            surface.SetStyle(preferences.ManualStyle);
            if (preferences.FollowWeather)
                await RefreshWeather();
            else
                SetWeatherStatus("未启用");
        };

        refreshItem.Click += async (sender, args) =>
        {
            weatherTimer.Stop();
            weatherTimer.Start();
            await RefreshWeather();
        };
        foreach (var provider in new[] { WeatherProvider.OpenMeteo, WeatherProvider.Nmc })
        {
            var option = new MenuItem { Header = WeatherService.ProviderName(provider), IsCheckable = true, Tag = provider };
            option.Click += async (sender, args) => await SelectWeatherProvider(provider);
            providerMenu.Items.Add(option);
        }
        sourceItem.Click += (sender, args) =>
        {
            string website = preferences.Provider == WeatherProvider.Nmc ? "https://www.nmc.cn/" : "https://open-meteo.com/";
            Process.Start(new ProcessStartInfo(website) { UseShellExecute = true });
        };

        weatherMenu.Items.Add(followItem);
        weatherMenu.Items.Add(weatherStatus);
        weatherMenu.Items.Add(checkStatus);
        weatherMenu.Items.Add(providerMenu);
        weatherMenu.Items.Add(cityItem);
        weatherMenu.Items.Add(refreshItem);
        weatherMenu.Items.Add(new Separator());
        weatherMenu.Items.Add(sourceItem);
        menu.Items.Add(manualMenu);
        menu.Items.Add(weatherMenu);
        menu.Items.Add(new Separator());

        surface.SetStyle(preferences.ManualStyle);
        SetWeatherStatus("未启用");
        UpdateModeChecks();
        weatherTimer.Tick += async (sender, args) =>
        {
            if (weatherRequest == null)
                await RefreshWeather();
        };
        weatherMenu.SubmenuOpened += async (sender, args) =>
        {
            if (args.OriginalSource != weatherMenu)
                return;

            DateTimeOffset now = DateTimeOffset.UtcNow;
            UpdateWeatherCheckStatus(now);
            if (preferences.FollowWeather && preferences.Provider == WeatherProvider.Nmc && weatherRequest == null
                && (!lastCheckedAt.HasValue || now - lastCheckedAt.Value >= NmcMenuRefreshInterval))
            {
                weatherTimer.Stop();
                weatherTimer.Start();
                await RefreshWeather();
            }
        };
        Loaded += async (sender, args) =>
        {
            if (!preferences.FollowWeather)
                return;

            weatherTimer.Start();
            await RefreshWeather();
        };
        Closed += (sender, args) =>
        {
            weatherTimer.Stop();
            CancelWeatherRequest();
        };
    }

    private void SelectManualStyle(WeatherStyle style)
    {
        CancelWeatherRequest();
        weatherTimer.Stop();
        preferences.ManualStyle = style;
        preferences.FollowWeather = false;
        preferences.Save();
        surface.SetStyle(style);
        SetWeatherStatus("未启用");
        UpdateModeChecks();
    }

    private void UpdateModeChecks()
    {
        bool automatic = preferences.FollowWeather;
        weatherTimer.Interval = preferences.Provider == WeatherProvider.Nmc ? NmcInterval : OpenMeteoInterval;
        foreach (MenuItem item in manualMenu.Items)
            item.IsChecked = !automatic && (WeatherStyle)item.Tag == preferences.ManualStyle;
        followItem.IsChecked = automatic;
        refreshItem.IsEnabled = automatic && weatherRequest == null;
        providerMenu.Header = "数据源 · " + WeatherService.ProviderName(preferences.Provider);
        foreach (MenuItem item in providerMenu.Items)
            item.IsChecked = (WeatherProvider)item.Tag == preferences.Provider;
        sourceItem.Header = preferences.Provider == WeatherProvider.Nmc ? "天气数据 · 中央气象台官网" : "天气数据 · Open-Meteo（CC BY 4.0）";
        manualMenu.Icon = automatic ? null : new TextBlock { Text = "●" };
        weatherMenu.Icon = automatic ? new TextBlock { Text = "●" } : null;
        UpdateWeatherCheckStatus(DateTimeOffset.UtcNow);
    }

    private void SetWeatherStatus(string description)
    {
        weatherStatus.Header = (preferences.ActiveCity ?? preferences.City).Name + " · " + description;
    }

    private async Task SelectWeatherProvider(WeatherProvider provider)
    {
        if (preferences.Provider == provider)
        {
            UpdateModeChecks();
            return;
        }

        CancelWeatherRequest();
        ResetWeatherReading();
        preferences.Provider = provider;
        preferences.Save();
        UpdateModeChecks();
        if (preferences.FollowWeather)
            await RefreshWeather();
        else
            SetWeatherStatus("未启用");
    }

    private void CancelWeatherRequest()
    {
        if (weatherRequest == null)
            return;
        weatherRequest.Cancel();
        weatherRequest = null;
    }

    private void ResetWeatherReading()
    {
        lastReading = null;
        lastCheckedAt = null;
        UpdateWeatherCheckStatus(DateTimeOffset.UtcNow);
    }

    private void UpdateWeatherCheckStatus(DateTimeOffset now)
    {
        bool show = preferences.FollowWeather && lastCheckedAt.HasValue;
        checkStatus.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show)
            return;

        string status = "最近检查 " + lastCheckedAt.Value.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        if (preferences.Provider == WeatherProvider.Nmc && lastReading != null && lastReading.PublishedAt.HasValue)
        {
            var published = new DateTimeOffset(lastReading.PublishedAt.Value, ChinaTimeOffset);
            int age = (int)Math.Floor((now - published).TotalMinutes);
            if (age >= 0)
                status += " · 距发布 " + age + " 分钟";
        }
        checkStatus.Header = status;
    }

    private async Task RefreshWeather()
    {
        if (!preferences.FollowWeather)
            return;

        CancelWeatherRequest();
        var provider = preferences.Provider;
        var city = preferences.ActiveCity;
        var request = new CancellationTokenSource();
        weatherRequest = request;
        refreshItem.IsEnabled = false;
        SetWeatherStatus("正在更新…");

        try
        {
            if (city == null)
            {
                city = await NmcWeather.MatchCityAsync(preferences.City, request.Token);
                if (weatherRequest != request)
                    return;
                if (city == null)
                {
                    SetWeatherStatus("中央气象台未匹配站点 · 请设置天气城市");
                    return;
                }

                preferences.SelectCity(city);
                preferences.Save();
            }

            WeatherReading reading = await WeatherService.CurrentAsync(city, provider, request.Token);
            if (weatherRequest != request)
                return;

            if (reading.Style.HasValue)
                surface.SetStyle(reading.Style.Value);
            lastReading = reading;
            string temperature = reading.Temperature.HasValue ? " · " + reading.Temperature.Value.ToString("0.#", CultureInfo.CurrentCulture) + " °C" : "";
            SetWeatherStatus(reading.Description + temperature + FormatTime(reading, provider));
        }
        catch (Exception error)
        {
            if (!WeatherService.IsRequestFailure(error))
                throw;
            if (weatherRequest == request)
                SetWeatherStatus(lastReading == null ? "天气暂不可用 · 保留当前样式" : "更新失败 · 上次" + FormatTime(lastReading, provider));
        }
        finally
        {
            if (weatherRequest == request)
            {
                weatherRequest = null;
                refreshItem.IsEnabled = preferences.FollowWeather;
                lastCheckedAt = DateTimeOffset.UtcNow;
                UpdateWeatherCheckStatus(lastCheckedAt.Value);
            }
            request.Dispose();
        }
    }

    private static string FormatTime(WeatherReading reading, WeatherProvider provider)
    {
        if (!reading.PublishedAt.HasValue)
            return "";

        string label = provider == WeatherProvider.Nmc ? "实况发布 " : "数据时刻 ";
        return " · " + label + reading.PublishedAt.Value.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
}
