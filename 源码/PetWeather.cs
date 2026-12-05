using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;

internal sealed partial class PetWindow
{
    private readonly PetPreferences preferences = PetPreferences.Load();
    private readonly DispatcherTimer weatherTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
    private readonly MenuItem manualMenu = new MenuItem { Header = "自定义样式" };
    private readonly MenuItem weatherMenu = new MenuItem { Header = "天气模式" };
    private readonly MenuItem followItem = new MenuItem { Header = "跟随实时天气", IsCheckable = true };
    private readonly MenuItem weatherStatus = new MenuItem { IsEnabled = false };
    private readonly MenuItem refreshItem = new MenuItem { Header = "立即刷新" };
    private CancellationTokenSource weatherRequest;
    private WeatherReading lastReading;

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
            if (lastReading != null)
            {
                WeatherStyle? style = WeatherStyles.FromCode(lastReading.Code, lastReading.IsDay == 1);
                if (style.HasValue)
                    surface.SetStyle(style.Value);
            }
            weatherTimer.Start();
            await RefreshWeather();
        };

        var cityItem = new MenuItem { Header = "设置天气城市…" };
        cityItem.Click += async (sender, args) =>
        {
            var dialog = new WeatherCityDialog(preferences.City) { Owner = this };
            if (dialog.ShowDialog() != true)
                return;

            preferences.City = dialog.SelectedCity;
            preferences.Save();
            lastReading = null;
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
        var sourceItem = new MenuItem { Header = "天气数据 · Open-Meteo（CC BY 4.0）" };
        sourceItem.Click += (sender, args) => Process.Start(new ProcessStartInfo("https://open-meteo.com/") { UseShellExecute = true });

        weatherMenu.Items.Add(followItem);
        weatherMenu.Items.Add(weatherStatus);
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
        weatherTimer.Tick += async (sender, args) => await RefreshWeather();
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
        foreach (MenuItem item in manualMenu.Items)
            item.IsChecked = !automatic && (WeatherStyle)item.Tag == preferences.ManualStyle;
        followItem.IsChecked = automatic;
        refreshItem.IsEnabled = automatic && weatherRequest == null;
        manualMenu.Icon = automatic ? null : new TextBlock { Text = "●" };
        weatherMenu.Icon = automatic ? new TextBlock { Text = "●" } : null;
    }

    private void SetWeatherStatus(string description)
    {
        weatherStatus.Header = preferences.City.Name + " · " + description;
    }

    private void CancelWeatherRequest()
    {
        if (weatherRequest == null)
            return;
        weatherRequest.Cancel();
        weatherRequest = null;
    }

    private async Task RefreshWeather()
    {
        if (!preferences.FollowWeather)
            return;

        CancelWeatherRequest();
        var city = preferences.City;
        var request = new CancellationTokenSource();
        weatherRequest = request;
        refreshItem.IsEnabled = false;
        SetWeatherStatus("正在更新…");

        try
        {
            WeatherReading reading = await WeatherService.CurrentAsync(city, request.Token);
            if (weatherRequest != request)
                return;

            WeatherStyle? style = WeatherStyles.FromCode(reading.Code, reading.IsDay == 1);
            if (!style.HasValue)
            {
                SetWeatherStatus("当前天气暂无对应造型");
                return;
            }

            surface.SetStyle(style.Value);
            lastReading = reading;
            string temperature = reading.Temperature.HasValue ? " · " + reading.Temperature.Value.ToString("0.#", CultureInfo.CurrentCulture) + " °C" : "";
            SetWeatherStatus(WeatherStyles.Name(style.Value) + temperature + FormatTime(reading));
        }
        catch (Exception error)
        {
            if (!WeatherService.IsRequestFailure(error))
                throw;
            if (weatherRequest == request)
                SetWeatherStatus(lastReading == null ? "天气暂不可用 · 保留当前样式" : "更新失败 · 上次" + FormatTime(lastReading));
        }
        finally
        {
            if (weatherRequest == request)
            {
                weatherRequest = null;
                refreshItem.IsEnabled = preferences.FollowWeather;
            }
            request.Dispose();
        }
    }

    private static string FormatTime(WeatherReading reading)
    {
        DateTime time;
        return DateTime.TryParseExact(reading.LocalTime, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out time) ? time.ToString(" · HH:mm", CultureInfo.InvariantCulture) : "";
    }
}
