using System.Globalization;
using ATC.Core;

namespace ATC.Presentation
{
    internal sealed class ClearanceDraft
    {
        public string Heading { get; set; }
        public string Altitude { get; set; }
        public string Speed { get; set; }

        public void Load(Aircraft flight)
        {
            Heading = flight?.TargetHeading.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
            Altitude = flight?.TargetAltitude.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
            Speed = flight?.TargetSpeed.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
        }

        public bool TryRead(out double heading, out double altitude, out double speed)
        {
            bool validHeading = TryNumber(Heading, out heading);
            bool validAltitude = TryNumber(Altitude, out altitude);
            bool validSpeed = TryNumber(Speed, out speed);
            return validHeading && validAltitude && validSpeed;
        }

        internal static bool TryNumber(string input, out double value) =>
            double.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
