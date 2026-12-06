using System;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;

internal static class NmcWeather
{
    private const string Website = "https://www.nmc.cn";

    [DataContract]
    private sealed class Response<T>
    {
        [DataMember(Name = "code", IsRequired = true)] public int Code { get; set; }
        [DataMember(Name = "data")] public T Data { get; set; }
    }

    [DataContract]
    private sealed class Conditions
    {
        [DataMember(Name = "real")] public Observation Real { get; set; }
    }

    [DataContract]
    private sealed class Observation
    {
        [DataMember(Name = "publish_time")] public string Time { get; set; }
        [DataMember(Name = "weather")] public ObservedWeather Weather { get; set; }
        [DataMember(Name = "sunriseSunset")] public Daylight Sun { get; set; }
    }

    [DataContract]
    private sealed class ObservedWeather
    {
        [DataMember(Name = "temperature")] public double? Temperature { get; set; }
        [DataMember(Name = "info")] public string Description { get; set; }
    }

    [DataContract]
    private sealed class Daylight
    {
        [DataMember(Name = "sunrise")] public string Sunrise { get; set; }
        [DataMember(Name = "sunset")] public string Sunset { get; set; }
    }

    public static async Task<WeatherCity[]> SearchAsync(string name, CancellationToken cancellation)
    {
        string query = NormalizeName(name);
        string url = Website + "/essearch/api/autocomplete?limit=10&q=" + Uri.EscapeDataString(query);
        Response<string[]> response = await WeatherService.GetAsync<Response<string[]>>(url, cancellation).ConfigureAwait(false);
        if (response == null || response.Code != 0)
            throw new SerializationException("NMC station search failed.");

        return (response.Data ?? new string[0]).Select(ParseStation).Where(city => city != null)
            .OrderByDescending(city => NormalizeName(city.Name) == query).ToArray();
    }

    public static async Task<WeatherCity> MatchCityAsync(WeatherCity existing, CancellationToken cancellation)
    {
        WeatherCity[] candidates = await SearchAsync(existing.Name, cancellation).ConfigureAwait(false);
        string name = NormalizeName(existing.Name);
        return candidates.Where(city => NormalizeName(city.Name) == name
                && Math.Abs(city.Latitude - existing.Latitude) <= 1 && Math.Abs(city.Longitude - existing.Longitude) <= 1.25)
            .OrderBy(city => Math.Abs(city.Latitude - existing.Latitude) + Math.Abs(city.Longitude - existing.Longitude))
            .FirstOrDefault();
    }

    public static async Task<WeatherReading> CurrentAsync(WeatherCity city, CancellationToken cancellation)
    {
        if (!ValidStation(city.StationCode))
            throw new SerializationException("Invalid NMC station code.");

        string url = Website + "/rest/weather?stationid=" + city.StationCode;
        Response<Conditions> response = await WeatherService.GetAsync<Response<Conditions>>(url, cancellation).ConfigureAwait(false);
        if (response == null || response.Code != 0 || response.Data == null || response.Data.Real == null || response.Data.Real.Weather == null)
            throw new SerializationException("Missing NMC observation.");

        Observation real = response.Data.Real;
        DateTime? observedAt = WeatherService.ParseTime(real.Time);
        string description = (real.Weather.Description ?? "").Trim();
        double? temperature = real.Weather.Temperature;
        return new WeatherReading
        {
            Description = description.Length == 0 || description == "9999" ? "实况未提供天气现象" : description,
            Style = MatchStyle(description, IsDay(real.Sun, observedAt)),
            PublishedAt = observedAt,
            Temperature = temperature >= -100 && temperature <= 70 ? temperature : null
        };
    }

    private static WeatherCity ParseStation(string row)
    {
        string[] cells = (row ?? "").Split('|');
        double longitude;
        double latitude;
        if (cells.Length < 6 || !ValidStation(cells[0]) || string.IsNullOrWhiteSpace(cells[1])
            || !double.TryParse(cells[4], NumberStyles.Float, CultureInfo.InvariantCulture, out longitude)
            || !double.TryParse(cells[5], NumberStyles.Float, CultureInfo.InvariantCulture, out latitude))
            return null;

        var city = new WeatherCity { StationCode = cells[0], Name = cells[1], Region = cells[2], Latitude = latitude, Longitude = longitude };
        return city.IsValid ? city : null;
    }

    public static bool ValidStation(string code)
    {
        return !string.IsNullOrEmpty(code) && code.Length <= 16 && code.All(character =>
            (character >= 'A' && character <= 'Z') || (character >= 'a' && character <= 'z') || (character >= '0' && character <= '9'));
    }

    private static string NormalizeName(string value)
    {
        string name = value.Trim();
        return name.Length > 2 ? name.TrimEnd('市', '区', '县') : name;
    }

    private static bool IsDay(Daylight daylight, DateTime? observedAt)
    {
        TimeSpan time = (observedAt ?? DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime).TimeOfDay;
        DateTime? sunrise = WeatherService.ParseTime(daylight == null ? null : daylight.Sunrise);
        DateTime? sunset = WeatherService.ParseTime(daylight == null ? null : daylight.Sunset);
        if (sunrise.HasValue && sunset.HasValue && sunrise.Value.TimeOfDay < sunset.Value.TimeOfDay)
            return time >= sunrise.Value.TimeOfDay && time < sunset.Value.TimeOfDay;
        return time >= TimeSpan.FromHours(6) && time < TimeSpan.FromHours(18);
    }

    private static WeatherStyle? MatchStyle(string description, bool isDay)
    {
        if (description.Contains("雷") || description.Contains("冰雹")) return WeatherStyle.Storm;
        if (description.Contains("雪")) return WeatherStyle.Snow;
        if (description.Contains("雨")) return WeatherStyle.Rain;
        if (description.Contains("雾") || description.Contains("霾")) return WeatherStyle.Fog;
        if (description.Contains("多云") || description.Contains("少云")) return isDay ? WeatherStyle.PartlyCloudy : WeatherStyle.CloudyNight;
        if (description.Contains("阴")) return WeatherStyle.Cloud;
        if (description.Contains("晴")) return isDay ? WeatherStyle.Sun : WeatherStyle.Moon;
        return null;
    }
}
