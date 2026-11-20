using System.Globalization;
using Verse;

namespace Arakos.CallATrader
{
    /// <summary>
    /// Parses, clamps, and normalizes minimum/maximum cost range text inputs for the settings UI.
    /// </summary>
    /// <remarks>
    /// All methods are pure, stateless, and thread-safe, executing in O(1) time and O(1) space.
    /// </remarks>
    internal static class CostRangeParser
    {
        private const string ZeroString = "0";

        /// <summary>
        /// Parses and normalizes an absolute silver cost range from string buffers.
        /// </summary>
        /// <param name="minBuffer">Current text buffer for the minimum value; updated when clamped or normalized.</param>
        /// <param name="maxBuffer">Current text buffer for the maximum value; updated when clamped or normalized.</param>
        /// <param name="fallbackRange">Fallback range used when a buffer cannot be parsed as an integer.</param>
        /// <param name="minInputChanged">Whether the minimum text field changed on the current UI frame.</param>
        /// <returns>The normalized non-negative <see cref="IntRange"/> where <c>min &lt;= max</c>.</returns>
        public static IntRange ParseAbsoluteRange(
            ref string minBuffer,
            ref string maxBuffer,
            IntRange fallbackRange,
            bool minInputChanged)
        {
            if (!int.TryParse(minBuffer, NumberStyles.Integer, CultureInfo.InvariantCulture, out int min))
            {
                min = fallbackRange.min;
            }

            if (!int.TryParse(maxBuffer, NumberStyles.Integer, CultureInfo.InvariantCulture, out int max))
            {
                max = fallbackRange.max;
            }

            if (min < 0)
            {
                min = 0;
                minBuffer = ZeroString;
            }

            if (max < 0)
            {
                max = 0;
                maxBuffer = ZeroString;
            }

            if (min > max)
            {
                if (minInputChanged)
                {
                    max = min;
                    maxBuffer = minBuffer;
                }
                else
                {
                    min = max;
                    minBuffer = maxBuffer;
                }
            }

            return new IntRange(min, max);
        }

        /// <summary>
        /// Parses and normalizes a relative colony-wealth cost percentage range from string buffers.
        /// </summary>
        /// <param name="minBuffer">Current text buffer for the minimum value; updated when clamped or normalized.</param>
        /// <param name="maxBuffer">Current text buffer for the maximum value; updated when clamped or normalized.</param>
        /// <param name="fallbackRange">Fallback range used when a buffer cannot be parsed as a finite float.</param>
        /// <param name="minInputChanged">Whether the minimum text field changed on the current UI frame.</param>
        /// <returns>The normalized non-negative <see cref="FloatRange"/> where <c>min &lt;= max</c>.</returns>
        public static FloatRange ParseRelativeRange(
            ref string minBuffer,
            ref string maxBuffer,
            FloatRange fallbackRange,
            bool minInputChanged)
        {
            if (!TryParseFiniteFloat(minBuffer, out float min))
            {
                min = fallbackRange.min;
            }

            if (!TryParseFiniteFloat(maxBuffer, out float max))
            {
                max = fallbackRange.max;
            }

            if (min < 0f)
            {
                min = 0f;
                minBuffer = ZeroString;
            }

            if (max < 0f)
            {
                max = 0f;
                maxBuffer = ZeroString;
            }

            if (min > max)
            {
                if (minInputChanged)
                {
                    max = min;
                    maxBuffer = minBuffer;
                }
                else
                {
                    min = max;
                    minBuffer = maxBuffer;
                }
            }

            return new FloatRange(min, max);
        }

        /// <summary>
        /// Formats an integer value using <see cref="CultureInfo.InvariantCulture"/>.
        /// </summary>
        /// <param name="value">The integer value to format.</param>
        /// <returns>Invariant string representation of <paramref name="value"/>.</returns>
        public static string FormatInt(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Formats a floating-point value using <see cref="CultureInfo.InvariantCulture"/>.
        /// </summary>
        /// <param name="value">The floating-point value to format.</param>
        /// <returns>Invariant string representation of <paramref name="value"/>.</returns>
        public static string FormatFloat(float value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static bool TryParseFiniteFloat(string input, out float value)
        {
            return float.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && float.IsFinite(value);
        }
    }
}
