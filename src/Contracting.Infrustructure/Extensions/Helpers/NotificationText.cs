using System.Globalization;
using Microsoft.Extensions.Localization;

namespace Contracting.Infrustructure.Extensions.Helpers
{
    /// <summary>
    /// The English and Arabic forms of one notification title or body. A notification is written
    /// in both languages when it is created, because the language that matters is the
    /// RECIPIENT's (their device, or the language their app is in when they open the list), not
    /// the language of whoever triggered the action.
    /// A plain string converts implicitly and is used as-is for both languages - for text that
    /// has no translation, such as a chat message or a user's own comment.
    /// </summary>
    public sealed record NotificationText(string En, string Ar)
    {
        public const string English = "en";
        public const string Arabic = "ar";

        public static implicit operator NotificationText(string? text) => new(text ?? string.Empty, text ?? string.Empty);

        /// <summary>The text for a language code such as "ar", "ar-EG" or "en"; English for anything else.</summary>
        public string For(string? language) =>
            IsArabic(language) && !string.IsNullOrWhiteSpace(Ar) ? Ar : En;

        public static bool IsArabic(string? language) =>
            !string.IsNullOrWhiteSpace(language)
            && language.StartsWith(Arabic, StringComparison.OrdinalIgnoreCase);

        /// <summary>"ar" or "en" for the UI culture of the current request.</summary>
        public static string CurrentLanguage =>
            IsArabic(CultureInfo.CurrentUICulture.Name) ? Arabic : English;
    }

    public static class BilingualLocalizerExtensions
    {
        /// <summary>
        /// Resolves a resource in BOTH English and Arabic, whatever the current request's culture.
        /// Arguments that are themselves <see cref="NotificationText"/> are filled in with the
        /// matching language (e.g. an Arabic project name inside the Arabic sentence).
        /// </summary>
        public static NotificationText Bilingual(this IStringLocalizer localizer, string key, params object?[] args) =>
            new(Resolve(localizer, key, NotificationText.English, args),
                Resolve(localizer, key, NotificationText.Arabic, args));

        private static string Resolve(IStringLocalizer localizer, string key, string language, object?[] args)
        {
            var originalUiCulture = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

                if (args.Length == 0)
                    return localizer[key].Value;

                var languageArgs = args
                    .Select(a => a is NotificationText text ? text.For(language) : a ?? string.Empty)
                    .ToArray();
                return localizer[key, languageArgs].Value;
            }
            finally
            {
                CultureInfo.CurrentUICulture = originalUiCulture;
            }
        }
    }
}
