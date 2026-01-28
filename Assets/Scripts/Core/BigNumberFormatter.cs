using System;
using BreakInfinity;

namespace IdleGame.Core
{
    /// <summary>
    /// Professional-grade number formatting system for idle games.
    /// Handles formatting from 0 to 10^308 with multiple notation systems.
    /// Optimized for minimal GC allocation.
    /// </summary>
    public static class BigNumberFormatter
    {
        // Short scale suffixes (American system)
        private static readonly string[] ShortScaleSuffixes = new string[]
        {
            "", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc",
            "UDc", "DDc", "TDc", "QaDc", "QiDc", "SxDc", "SpDc", "OcDc", "NoDc", "Vg",
            "UVg", "DVg", "TVg", "QaVg", "QiVg", "SxVg", "SpVg", "OcVg", "NoVg", "Tg",
            "UTg", "DTg", "TTg", "QaTg", "QiTg", "SxTg", "SpTg", "OcTg", "NoTg", "Qag",
            "UQag", "DQag", "TQag", "QaQag", "QiQag", "SxQag", "SpQag", "OcQag", "NoQag", "Qig",
            "UQig", "DQig", "TQig", "QaQig", "QiQig", "SxQig", "SpQig", "OcQig", "NoQig", "Sxg",
            "USxg", "DSxg", "TSxg", "QaSxg", "QiSxg", "SxSxg", "SpSxg", "OcSxg", "NoSxg", "Spg",
            "USpg", "DSpg", "TSpg", "QaSpg", "QiSpg", "SxSpg", "SpSpg", "OcSpg", "NoSpg", "Og",
            "UOg", "DOg", "TOg", "QaOg", "QiOg", "SxOg", "SpOg", "OcOg", "NoOg", "Ng",
            "UNg", "DNg", "TNg", "QaNg", "QiNg", "SxNg", "SpNg", "OcNg", "NoNg", "Ce"
        };

        // Letter notation (AA, AB, AC...)
        private static readonly string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        /// <summary>
        /// Format a BigDouble with automatic suffix selection.
        /// </summary>
        public static string Format(BigDouble value, int decimals = 2, NotationType notation = NotationType.ShortScale)
        {
            if (value < 0)
                return "-" + Format(-value, decimals, notation);

            if (BigDouble.IsInfinity(value))
                return "Infinity";

            if (BigDouble.IsNaN(value))
                return "NaN";

            // Small numbers - show exact value
            if (value < 1000)
            {
                if (value < 0.01 && value > 0)
                    return value.ToString("F" + decimals);
                
                return value < 10 ? value.ToString("F" + decimals) : value.ToString("F" + Math.Max(0, decimals - 1));
            }

            switch (notation)
            {
                case NotationType.ShortScale:
                    return FormatShortScale(value, decimals);
                
                case NotationType.Letter:
                    return FormatLetter(value, decimals);
                
                case NotationType.Scientific:
                    return FormatScientific(value, decimals);
                
                default:
                    return FormatShortScale(value, decimals);
            }
        }

        /// <summary>
        /// Format using short scale (K, M, B, T, etc.)
        /// </summary>
        private static string FormatShortScale(BigDouble value, int decimals)
        {
            int exponent = (int)Math.Floor(BigDouble.Log10(value));
            int tier = exponent / 3;

            // Beyond our suffix array, use scientific notation
            if (tier >= ShortScaleSuffixes.Length)
                return FormatScientific(value, decimals);

            BigDouble scaledValue = value / BigDouble.Pow(10, tier * 3);
            string suffix = ShortScaleSuffixes[tier];

            // Adjust decimals based on magnitude
            int adjustedDecimals = scaledValue < 10 ? decimals : Math.Max(0, decimals - 1);

            return scaledValue.ToString("F" + adjustedDecimals) + suffix;
        }

        /// <summary>
        /// Format using letter notation (AA, AB, AC...)
        /// </summary>
        private static string FormatLetter(BigDouble value, int decimals)
        {
            int exponent = (int)Math.Floor(BigDouble.Log10(value));
            int tier = (exponent / 3) - 1; // Offset by 1 (1000 = A)

            if (tier < 0)
                return value.ToString("F" + decimals);

            BigDouble scaledValue = value / BigDouble.Pow(10, (tier + 1) * 3);
            string suffix = GetLetterSuffix(tier);

            int adjustedDecimals = scaledValue < 10 ? decimals : Math.Max(0, decimals - 1);

            return scaledValue.ToString("F" + adjustedDecimals) + suffix;
        }

        /// <summary>
        /// Get letter suffix for a given tier (A, B, C... AA, AB...)
        /// </summary>
        private static string GetLetterSuffix(int tier)
        {
            if (tier < 26)
                return Letters[tier].ToString();

            // For tiers beyond Z, use combinations (AA, AB, etc.)
            string result = "";
            int remaining = tier;

            while (remaining >= 0)
            {
                result = Letters[remaining % 26] + result;
                remaining = (remaining / 26) - 1;
            }

            return result;
        }

        /// <summary>
        /// Format in scientific notation (1.23e45)
        /// </summary>
        private static string FormatScientific(BigDouble value, int decimals)
        {
            if (value == 0)
                return "0";

            int exponent = (int)Math.Floor(BigDouble.Log10(value));
            BigDouble mantissa = value / BigDouble.Pow(10, exponent);

            return mantissa.ToString("F" + decimals) + "e" + exponent;
        }

        /// <summary>
        /// Format with time units (for production rates: /s, /min, /hr)
        /// </summary>
        public static string FormatRate(BigDouble valuePerSecond, int decimals = 2, NotationType notation = NotationType.ShortScale)
        {
            return Format(valuePerSecond, decimals, notation) + "/s";
        }

        /// <summary>
        /// Format time duration in human-readable format
        /// </summary>
        public static string FormatTime(double seconds)
        {
            if (seconds < 0)
                return "0s";

            if (seconds < 60)
                return $"{seconds:F0}s";

            if (seconds < 3600)
            {
                int minutes = (int)(seconds / 60);
                int secs = (int)(seconds % 60);
                return secs > 0 ? $"{minutes}m {secs}s" : $"{minutes}m";
            }

            if (seconds < 86400)
            {
                int hours = (int)(seconds / 3600);
                int minutes = (int)((seconds % 3600) / 60);
                return minutes > 0 ? $"{hours}h {minutes}m" : $"{hours}h";
            }

            int days = (int)(seconds / 86400);
            int remainingHours = (int)((seconds % 86400) / 3600);
            return remainingHours > 0 ? $"{days}d {remainingHours}h" : $"{days}d";
        }

        /// <summary>
        /// Compact format for UI (removes decimals when space is tight)
        /// </summary>
        public static string FormatCompact(BigDouble value, NotationType notation = NotationType.ShortScale)
        {
            return Format(value, value < 1000 ? 0 : 1, notation);
        }

        /// <summary>
        /// Parse formatted string back to BigDouble (for save data validation)
        /// </summary>
        public static bool TryParse(string formattedValue, out BigDouble result)
        {
            result = 0;

            if (string.IsNullOrEmpty(formattedValue))
                return false;

            try
            {
                // Handle scientific notation
                if (formattedValue.Contains("e") || formattedValue.Contains("E"))
                {
                    result = BigDouble.Parse(formattedValue);
                    return true;
                }

                // Remove suffix and parse
                string numberPart = formattedValue;
                string suffix = "";
                
                for (int i = formattedValue.Length - 1; i >= 0; i--)
                {
                    if (!char.IsDigit(formattedValue[i]) && formattedValue[i] != '.')
                    {
                        numberPart = formattedValue.Substring(0, i + 1);
                        suffix = formattedValue.Substring(i + 1);
                        break;
                    }
                }

                BigDouble baseValue = BigDouble.Parse(numberPart);

                int tier = Array.IndexOf(ShortScaleSuffixes, suffix);
                if (tier >= 0)
                {
                    result = baseValue * BigDouble.Pow(10, tier * 3);
                    return true;
                }

                result = baseValue;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Notation types for number formatting
    /// </summary>
    public enum NotationType
    {
        ShortScale,  // K, M, B, T (default for most idle games)
        Letter,      // A, B, C, AA, AB
        Scientific   // 1.23e45
    }
}