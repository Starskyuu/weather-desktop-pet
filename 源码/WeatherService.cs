using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;

internal enum WeatherStyle { Sun, PartlyCloudy, Cloud, Rain, Storm, Snow, Fog, Moon, CloudyNight }

internal static class WeatherStyles
{
    public static readonly string[] Names = { "晴天", "晴间多云", "阴天", "下雨", "雷雨", "下雪", "雾天", "晴夜", "多云夜" };

    public static string Name(WeatherStyle style) { return Names[(int)style]; }

    public static WeatherStyle? FromCode(int code, bool isDay)
    {
        switch (code)
        {
            case 0: case 1: return isDay ? WeatherStyle.Sun : WeatherStyle.Moon;
            case 2: return isDay ? WeatherStyle.PartlyCloudy : WeatherStyle.CloudyNight;
            case 3: return WeatherStyle.Cloud;
            case 45: case 48: return WeatherStyle.Fog;
            case 51: case 53: case 55: case 56: case 57:
            case 61: case 63: case 65: case 66: case 67:
            case 80: case 81: case 82: return WeatherStyle.Rain;
            case 71: case 73: case 75: case 77: case 85: case 86: return WeatherStyle.Snow;
            case 95: case 96: case 97: case 99: return WeatherStyle.Storm;
            default: return null;
        }
    }
}

[DataContract]
internal sealed class WeatherCity
{
    [DataMember(Name = "name")] public string Name;
    [DataMember(Name = "admin1")] public string Region;
    [DataMember(Name = "country")] public string Country;
    [DataMember(Name = "latitude", IsRequired = true)] public double Latitude;
    [DataMember(Name = "longitude", IsRequired = true)] public double Longitude;

    public string Label
    {
        get
        {
            return string.Join(" · ", new[] { Name, Region, Country }.Where(part => !string.IsNullOrWhiteSpace(part)).Distinct());
        }
    }

    public bool IsValid
    {
        get { return !string.IsNullOrWhiteSpace(Name) && Math.Abs(Latitude) <= 90 && Math.Abs(Longitude) <= 180; }
    }

    public static WeatherCity Beijing()
    {
        return new WeatherCity { Name = "北京", Country = "中国", Region = "北京市", Latitude = 39.9075, Longitude = 116.39723 };
    }
}

[DataContract]
internal sealed class WeatherReading
{
    [DataMember(Name = "time")] public string LocalTime { get; set; }
    [DataMember(Name = "weather_code", IsRequired = true)] public int Code { get; set; }
    [DataMember(Name = "is_day", IsRequired = true)] public int IsDay { get; set; }
    [DataMember(Name = "temperature_2m")] public double? Temperature { get; set; }
}

internal static class WeatherService
{
    private static readonly HttpClient Client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

    static WeatherService()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
    }

    [DataContract]
    private sealed class Forecast
    {
        [DataMember(Name = "current", IsRequired = true)] public WeatherReading Current { get; set; }
    }

    [DataContract]
    private sealed class SearchResults
    {
        [DataMember(Name = "results")] public WeatherCity[] Cities { get; set; }
    }

    public static async Task<WeatherReading> CurrentAsync(WeatherCity city, CancellationToken cancellation)
    {
        string url = string.Format(CultureInfo.InvariantCulture,
            "https://api.open-meteo.com/v1/forecast?latitude={0:F5}&longitude={1:F5}&current=weather_code,is_day,temperature_2m&timezone=auto",
            city.Latitude, city.Longitude);
        Forecast forecast = await GetAsync<Forecast>(url, cancellation).ConfigureAwait(false);
        if (forecast == null || forecast.Current == null)
            throw new SerializationException("Missing current conditions.");
        return forecast.Current;
    }

    public static async Task<WeatherCity[]> FindCitiesAsync(string name, CancellationToken cancellation)
    {
        WeatherCity[] cities = await SearchAsync(name, cancellation).ConfigureAwait(false);
        if (cities.Length == 0 && name.Length > 2 && name.EndsWith("市", StringComparison.Ordinal))
            cities = await SearchAsync(name.Substring(0, name.Length - 1), cancellation).ConfigureAwait(false);
        return cities;
    }

    private static async Task<WeatherCity[]> SearchAsync(string name, CancellationToken cancellation)
    {
        string url = "https://geocoding-api.open-meteo.com/v1/search?count=12&language=zh&name=" + Uri.EscapeDataString(name);
        SearchResults result = await GetAsync<SearchResults>(url, cancellation).ConfigureAwait(false);
        return (result == null || result.Cities == null ? Enumerable.Empty<WeatherCity>() : result.Cities)
            .Where(city => city != null && city.IsValid).ToArray();
    }

    private static async Task<T> GetAsync<T>(string url, CancellationToken cancellation)
    {
        using (HttpResponseMessage response = await Client.GetAsync(url, cancellation).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            using (Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }
    }

    public static bool IsRequestFailure(Exception error)
    {
        return error is HttpRequestException || error is OperationCanceledException || error is IOException || error is SerializationException;
    }
}

[DataContract]
internal sealed class PetPreferences
{
    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WeatherDesktopPet", "settings.json");

    [DataMember] public bool FollowWeather;
    [DataMember] public WeatherStyle ManualStyle;
    [DataMember] public WeatherCity City;

    public static PetPreferences Load()
    {
        try
        {
            using (FileStream file = File.OpenRead(StorePath))
            {
                var settings = (PetPreferences)new DataContractJsonSerializer(typeof(PetPreferences)).ReadObject(file);
                if (settings != null && Enum.IsDefined(typeof(WeatherStyle), settings.ManualStyle) && settings.City != null && settings.City.IsValid)
                    return settings;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (SerializationException) { }

        return new PetPreferences { ManualStyle = WeatherStyle.Snow, City = WeatherCity.Beijing() };
    }

    public void Save()
    {
        string temporary = StorePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath));
            using (var file = File.Create(temporary))
                new DataContractJsonSerializer(typeof(PetPreferences)).WriteObject(file, this);
            if (File.Exists(StorePath))
                File.Replace(temporary, StorePath, null);
            else
                File.Move(temporary, StorePath);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
