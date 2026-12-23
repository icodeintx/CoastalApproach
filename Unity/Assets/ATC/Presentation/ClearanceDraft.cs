using System.Globalization;

namespace ATC.Presentation
{
    internal static class ClearanceDraft
    {
        public static bool IsEdited(string text, string assigned) => text != assigned &&
            (!TryNumber(text, out double entered) || !TryNumber(assigned, out double original) || entered != original);

        public static bool TryReadChange(string text, string assigned, out double? change)
        {
            change = null;
            if (!IsEdited(text, assigned)) return true;
            if (!TryNumber(text, out double value)) return false;
            change = value;
            return true;
        }

        internal static bool TryNumber(string input, out double value) =>
            double.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
