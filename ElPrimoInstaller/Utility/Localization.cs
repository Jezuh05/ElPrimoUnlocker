using System;
using System.Globalization;

namespace ElPrimoInstaller.Utility;

/// <summary>
/// Lightweight bilingual (English / Spanish) localization helper with automatic OS language detection.
/// </summary>
internal static class L
{
    internal static bool IsSpanish => IsSpanishFor(Program.Language, CultureInfo.CurrentUICulture);

    internal static bool IsSpanishFor(AppLanguage language, CultureInfo uiCulture) => language switch
    {
        AppLanguage.Spanish => true,
        AppLanguage.English => false,
        _ => uiCulture?.TwoLetterISOLanguageName.Equals("es", StringComparison.OrdinalIgnoreCase) == true
    };

    internal static string Get(string en, string es) => IsSpanish ? es : en;
}
