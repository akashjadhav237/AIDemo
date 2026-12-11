using AIApp.Shared;

namespace AIApp.Business;

public interface IWeatherForecastService
{
    IReadOnlyList<WeatherForecast> GetForecasts();
}
