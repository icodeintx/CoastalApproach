using System;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace ATC.Core
{
    public static class ScenarioJson
    {
        public const int SupportedVersion = 1;

        public static ScenarioDefinition Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 262144)
                throw new FormatException("Scenario JSON is empty or exceeds 262,144 characters.");

            ScenarioJsonDocument document;
            try
            {
                using var input = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), new XmlDictionaryReaderQuotas());
                var serializer = new DataContractJsonSerializer(typeof(ScenarioJsonDocument));
                document = (ScenarioJsonDocument)serializer.ReadObject(input);
                if (input.MoveToContent() != XmlNodeType.None)
                    throw new FormatException("Unexpected content after the scenario JSON object.");
            }
            catch (Exception ex) when (ex is SerializationException || ex is XmlException)
            {
                throw new FormatException("Invalid scenario JSON. Check syntax and required fields. " +
                    (ex.InnerException?.Message ?? ex.Message), ex);
            }

            if (document == null) throw new FormatException("Scenario JSON must contain one object.");
            if (document.Version != SupportedVersion)
                throw new FormatException($"Scenario version {document.Version} is unsupported. Use version {SupportedVersion}.");

            try
            {
                return new ScenarioDefinition(document.Id, document.Name, document.AdvanceNoticeSeconds,
                    document.Arrivals?.Select(entry => entry == null ? null : new ScenarioArrival(
                        entry.Callsign, entry.AtSeconds, entry.Gate, new Position(entry.EastNm, entry.NorthNm),
                        entry.Heading, entry.AltitudeFt, entry.SpeedKt, entry.JitterNm,
                        ParsePerformance(entry.Callsign, entry.Performance), entry.HasFlightPlan ?? true, entry.InboundHandoff,
                        entry.HasAdsb ?? true)),
                    document.Departures?.Select(entry => entry == null ? null : new ScenarioDeparture(
                        entry.Callsign, entry.AtSeconds, entry.ExitGate, ParsePerformance(entry.Callsign, entry.Performance))),
                    document.Wind == null ? default : new Wind(document.Wind.FromDegrees, document.Wind.Knots));
            }
            catch (ArgumentException ex)
            {
                throw new FormatException(ex.Message, ex);
            }
        }

        private static AircraftPerformance ParsePerformance(string callsign, string performance)
        {
            return performance?.ToLowerInvariant() switch
            {
                null or "medium" => AircraftPerformance.Medium,
                "light" => AircraftPerformance.Light,
                "heavy" => AircraftPerformance.Heavy,
                _ => throw new ArgumentException($"{callsign}: unknown performance profile '{performance}'. Use light, medium, or heavy.")
            };
        }
    }

    [DataContract]
    internal sealed class ScenarioJsonDocument
    {
        [DataMember(Name = "version", IsRequired = true)] public int Version { get; set; }
        [DataMember(Name = "id", IsRequired = true)] public string Id { get; set; }
        [DataMember(Name = "name", IsRequired = true)] public string Name { get; set; }
        [DataMember(Name = "advanceNoticeSeconds", IsRequired = true)] public int AdvanceNoticeSeconds { get; set; }
        [DataMember(Name = "arrivals", IsRequired = true)] public ScenarioJsonArrival[] Arrivals { get; set; }
        [DataMember(Name = "departures")] public ScenarioJsonDeparture[] Departures { get; set; }
        [DataMember(Name = "wind")] public ScenarioJsonWind Wind { get; set; }
    }

    [DataContract]
    internal sealed class ScenarioJsonWind
    {
        [DataMember(Name = "fromDegrees", IsRequired = true)] public double FromDegrees { get; set; }
        [DataMember(Name = "knots", IsRequired = true)] public double Knots { get; set; }
    }

    [DataContract]
    internal sealed class ScenarioJsonDeparture
    {
        [DataMember(Name = "callsign", IsRequired = true)] public string Callsign { get; set; }
        [DataMember(Name = "atSeconds", IsRequired = true)] public int AtSeconds { get; set; }
        [DataMember(Name = "exitGate", IsRequired = true)] public string ExitGate { get; set; }
        [DataMember(Name = "performance")] public string Performance { get; set; }
    }

    [DataContract]
    internal sealed class ScenarioJsonArrival
    {
        [DataMember(Name = "callsign", IsRequired = true)] public string Callsign { get; set; }
        [DataMember(Name = "atSeconds", IsRequired = true)] public int AtSeconds { get; set; }
        [DataMember(Name = "gate", IsRequired = true)] public string Gate { get; set; }
        [DataMember(Name = "eastNm", IsRequired = true)] public double EastNm { get; set; }
        [DataMember(Name = "northNm", IsRequired = true)] public double NorthNm { get; set; }
        [DataMember(Name = "heading", IsRequired = true)] public double Heading { get; set; }
        [DataMember(Name = "altitudeFt", IsRequired = true)] public double AltitudeFt { get; set; }
        [DataMember(Name = "speedKt", IsRequired = true)] public double SpeedKt { get; set; }
        [DataMember(Name = "jitterNm")] public double JitterNm { get; set; }
        [DataMember(Name = "performance")] public string Performance { get; set; }
        [DataMember(Name = "hasFlightPlan")] public bool? HasFlightPlan { get; set; }
        [DataMember(Name = "inboundHandoff")] public bool InboundHandoff { get; set; }
        [DataMember(Name = "hasAdsb")] public bool? HasAdsb { get; set; }
    }
}
