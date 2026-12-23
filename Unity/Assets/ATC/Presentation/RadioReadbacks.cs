using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace ATC.Presentation
{
    internal sealed class RadioReadbacks : IDisposable
    {
        private static readonly string[] Digits =
            { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine" };

        // The command is fixed. Clearance text goes through stdin as plain speech, never as PowerShell or SSML.
        private const string SpeechWorker = @"
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Speech
$voice = New-Object System.Speech.Synthesis.SpeechSynthesizer
try {
    $controller = $voice.Voice
    $pilot = $voice.GetInstalledVoices() | Where-Object {
        $_.Enabled -and $_.VoiceInfo.Name -ne $controller.Name -and
            $_.VoiceInfo.Culture.Equals($controller.Culture)
    } | Select-Object -First 1
    $pilotStyle = New-Object System.Speech.Synthesis.PromptStyle
    $pilotStyle.Rate = [System.Speech.Synthesis.PromptRate]::Slow

    while ($null -ne ($line = [Console]::ReadLine())) {
        $volume, $encodedMessage, $encodedReply = $line -split '\|', 3
        if ([string]::IsNullOrEmpty($encodedMessage)) {
            $voice.SpeakAsyncCancelAll()
            continue
        }
        $voice.Volume = [int]$volume
        $prompt = [System.Speech.Synthesis.PromptBuilder]::new($controller.Culture)
        $prompt.AppendText([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encodedMessage)))
        if (-not [string]::IsNullOrEmpty($encodedReply)) {
            $prompt.AppendBreak([TimeSpan]::FromMilliseconds(450))
            if ($null -ne $pilot) { $prompt.StartVoice($pilot.VoiceInfo.Name) }
            $prompt.StartStyle($pilotStyle)
            $prompt.AppendText([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encodedReply)))
            $prompt.EndStyle()
            if ($null -ne $pilot) { $prompt.EndVoice() }
        }
        $null = $voice.SpeakAsync($prompt)
    }
}
finally { $voice.Dispose() }
";

        public static bool Supported => Application.platform is RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor;
        private Process worker;

        public bool TrySpeak(string message, int volume, string pilotReply = null)
        {
            if (!Supported || volume <= 0) return false;
            try
            {
                if (worker == null) StartWorker();
                if (worker.HasExited) return false;
                Write(volume, message, pilotReply);
                return true;
            }
            catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException)
            {
                return false;
            }
        }

        public void Cancel()
        {
            try
            {
                if (worker != null && !worker.HasExited) Write(0, "");
            }
            catch (Exception error) when (error is IOException or InvalidOperationException) { }
        }

        public void Dispose()
        {
            if (worker == null) return;
            Cancel();
            try { worker.StandardInput.Close(); }
            catch (Exception error) when (error is IOException or InvalidOperationException) { }
            worker.Dispose();
            worker = null;
        }

        public static string SpeakIdentifier(string value)
        {
            var words = new StringBuilder();
            foreach (char character in value)
            {
                if (character >= '0' && character <= '9')
                {
                    if (words.Length > 0 && words[words.Length - 1] != ' ') words.Append(' ');
                    words.Append(Digits[character - '0']).Append(' ');
                }
                else
                {
                    words.Append(char.ToLowerInvariant(character));
                }
            }
            return words.ToString().Trim();
        }

        public static (string Controller, string Pilot) VectorPhrases(double? heading, double? altitude, double? speed)
        {
            var controller = new List<string>(3);
            var pilot = new List<string>(3);
            if (heading.HasValue)
            {
                string value = SpeakIdentifier(heading.Value.ToString("000", CultureInfo.InvariantCulture));
                controller.Add($"fly heading {value}");
                pilot.Add($"heading {value}");
            }
            if (altitude.HasValue)
            {
                string value = altitude.Value.ToString("0.##", CultureInfo.InvariantCulture);
                controller.Add($"maintain {value} feet");
                pilot.Add($"maintaining {value} feet");
            }
            if (speed.HasValue)
            {
                string value = SpeakIdentifier(speed.Value.ToString("0.##", CultureInfo.InvariantCulture));
                controller.Add($"speed {value} knots");
                pilot.Add($"{value} knots");
            }
            return (string.Join(", ", controller), string.Join(", ", pilot));
        }

        public static string SpeakFix(string fix) => fix == "ANCHR" ? "Anchor" : fix;

        public static string SpeakRunway(string runway) => runway[runway.Length - 1] switch
        {
            'L' => SpeakIdentifier(runway.TrimEnd('L')) + " left",
            'R' => SpeakIdentifier(runway.TrimEnd('R')) + " right",
            _ => SpeakIdentifier(runway)
        };

        private void StartWorker()
        {
            string executable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe");
            string command = Convert.ToBase64String(Encoding.Unicode.GetBytes(SpeechWorker));
            worker = Process.Start(new ProcessStartInfo(executable, "-NoProfile -NonInteractive -EncodedCommand " + command)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true
            });
            if (worker == null) throw new InvalidOperationException("The Windows speech worker could not start.");
        }

        private void Write(int volume, string message, string pilotReply = null)
        {
            string encodedMessage = Convert.ToBase64String(Encoding.UTF8.GetBytes(message));
            string encodedReply = pilotReply == null ? "" : Convert.ToBase64String(Encoding.UTF8.GetBytes(pilotReply));
            worker.StandardInput.WriteLine(volume.ToString(CultureInfo.InvariantCulture) + "|" + encodedMessage + "|" + encodedReply);
            worker.StandardInput.Flush();
        }
    }
}
