using System.Globalization;

namespace IAConector.Desktop.Services;

public static class RelativeTime {

    public static string Ago(DateTimeOffset at, DateTimeOffset now) {
        var elapsed = now - at;
        if(elapsed < TimeSpan.FromMinutes(1)) {
            return "hace un momento";
        }

        if(elapsed < TimeSpan.FromHours(1)) {
            return $"hace {(int)elapsed.TotalMinutes} min";
        }

        if(elapsed < TimeSpan.FromDays(1)) {
            return $"hace {(int)elapsed.TotalHours} h";
        }

        return elapsed < TimeSpan.FromDays(30)
            ? $"hace {(int)elapsed.TotalDays} d"
            : $"el {at.ToLocalTime().ToString("d 'de' MMMM", CultureInfo.GetCultureInfo("es"))}";
    }

    public static string Since(TimeSpan uptime) {
        if(uptime < TimeSpan.FromMinutes(1)) {
            return "Desde hace un momento";
        }

        if(uptime < TimeSpan.FromHours(1)) {
            return $"Desde hace {(int)uptime.TotalMinutes} min";
        }

        return uptime < TimeSpan.FromDays(1)
            ? $"Desde hace {(int)uptime.TotalHours} h {uptime.Minutes} min"
            : $"Desde hace {(int)uptime.TotalDays} d {uptime.Hours} h";
    }
}
