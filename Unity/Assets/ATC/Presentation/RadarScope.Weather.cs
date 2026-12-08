using System.Collections.Generic;
using UnityEngine;
using Position = ATC.Core.Position;

namespace ATC.Presentation
{
    internal sealed partial class RadarScope
    {
        private const float WeatherSampleNm = 1.25f;
        private const float MinimumWeatherReturn = 0.28f;
        private static readonly Color LightReturn = new Color(0.12f, 0.40f, 0.34f, 0.17f);
        private static readonly Color HeavyReturn = new Color(0.48f, 0.56f, 0.31f, 0.33f);
        private static readonly Rect WeatherPlot = new Rect(0, 0, 850, 701);
        private static readonly (Position Origin, float Strength)[] WeatherSamples = BuildWeatherSamples();

        private static (Position Origin, float Strength)[] BuildWeatherSamples()
        {
            var samples = new List<(Position, float)>();
            for (int row = -25; row <= 25; row++)
            for (int column = -25; column <= 25; column++)
            {
                float east = (column + 0.5f) * WeatherSampleNm;
                float north = (row + 0.5f) * WeatherSampleNm;
                // A broken inland band and a separate offshore cell, fixed in map coordinates.
                float inland = 0.88f * WeatherEcho(east + 11, north - 8, 14, 8, 0.55f) +
                    0.52f * WeatherEcho(east + 21, north - 3, 10, 7, 0.2f);
                float offshore = WeatherEcho(east - 17, north + 11, 11, 15, -0.38f);
                float variation = 0.07f * Mathf.Sin(east * 0.59f + north * 0.71f) * Mathf.Cos(north * 0.48f - east * 0.33f);
                float strength = Mathf.Max(inland, offshore) + variation;
                if (strength * 1.25f >= MinimumWeatherReturn)
                    samples.Add((new Position(column * WeatherSampleNm, (row + 1) * WeatherSampleNm), strength));
            }
            return samples.ToArray();
        }

        private static float WeatherEcho(float east, float north, float width, float height, float slant)
        {
            float x = (east + slant * north) / width;
            float y = north / height;
            return Mathf.Exp(-(x * x + y * y) * 1.6f);
        }

        private void DrawPrecipitation()
        {
            float intensity = display.Precipitation switch
            {
                ScopePrecipitation.Light => 0.62f,
                ScopePrecipitation.Moderate => 0.92f,
                ScopePrecipitation.Heavy => 1.25f,
                _ => 0
            };
            if (intensity == 0) return;

            float size = WeatherSampleNm * PixelsPerNm;
            foreach (var sample in WeatherSamples)
            {
                float strength = sample.Strength * intensity;
                if (strength < MinimumWeatherReturn) continue;
                Vector2 origin = Map(sample.Origin);
                var tile = new Rect(origin.x, origin.y, size, size);
                if (!WeatherPlot.Overlaps(tile)) continue;
                Color color = Color.Lerp(LightReturn, HeavyReturn, Mathf.InverseLerp(MinimumWeatherReturn, 1.25f, strength));
                Fill(tile, color);
            }
        }
    }
}
