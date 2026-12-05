using System.Globalization;

namespace Plataforma.Launcher.Services;

/// <summary>Brazilian money, relative dates and playtime, matching the web portal wording.</summary>
public static class DisplayFormat
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Brl(long cents) => (cents / 100m).ToString("C2", PtBr);

    /// <summary>Price after the active discount (same rounding as the API).</summary>
    public static int EffectivePriceCents(int priceCents, int discountPercent)
    {
        if (priceCents <= 0)
        {
            return 0;
        }

        var percent = Math.Clamp(discountPercent, 0, 100);
        return percent == 0 ? priceCents : (int)(((long)priceCents * (100 - percent) + 50) / 100);
    }

    public static string RelativeTime(DateTimeOffset value, DateTimeOffset? now = null)
    {
        var elapsed = (now ?? DateTimeOffset.UtcNow) - value;
        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return "agora mesmo";
        }

        if (elapsed < TimeSpan.FromHours(1))
        {
            return $"há {(int)elapsed.TotalMinutes} min";
        }

        if (elapsed < TimeSpan.FromDays(1))
        {
            return $"há {(int)elapsed.TotalHours} h";
        }

        if (elapsed < TimeSpan.FromDays(30))
        {
            var days = (int)elapsed.TotalDays;
            return days == 1 ? "ontem" : $"há {days} dias";
        }

        return $"em {value.ToLocalTime():dd/MM/yyyy}";
    }

    public static string Playtime(long seconds)
    {
        if (seconds <= 0)
        {
            return "0 min";
        }

        if (seconds < 3600)
        {
            return $"{Math.Max(1, seconds / 60)} min";
        }

        var hours = seconds / 3600d;
        return hours < 10 ? $"{hours.ToString("0.#", PtBr)} h" : $"{Math.Round(hours):0} h";
    }

    public static string Countdown(TimeSpan remaining) =>
        remaining <= TimeSpan.Zero ? "00:00" : $"{(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}";

    /// <summary>Parses "50", "50,00" or "R$ 50,90" into cents; null when not a positive amount.</summary>
    public static int? ParseBrlToCents(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var cleaned = text.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        return decimal.TryParse(cleaned, NumberStyles.Number, PtBr, out var value) && value > 0
            ? (int)Math.Round(value * 100m, MidpointRounding.AwayFromZero)
            : null;
    }
}
