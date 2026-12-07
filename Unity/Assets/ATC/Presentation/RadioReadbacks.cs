using System;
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
    while ($null -ne ($line = [Console]::ReadLine())) {
        $volume, $encodedMessage = $line -split '\|', 2
        $voice.SpeakAsyncCancelAll()
        if ($encodedMessage.Length -gt 0) {
            $voice.Volume = [int]$volume
            $message = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encodedMessage))
            $null = $voice.SpeakAsync($message)
        }
    }
}
finally { $voice.Dispose() }
";

        public static bool Supported => Application.platform is RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor;
        private Process worker;

        public bool TrySpeak(string message, int volume)
        {
            if (!Supported || volume <= 0) return false;
            try
            {
                if (worker == null) StartWorker();
                if (worker.HasExited) return false;
                Write(volume, message);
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

        private void Write(int volume, string message)
        {
            string encodedMessage = Convert.ToBase64String(Encoding.UTF8.GetBytes(message));
            worker.StandardInput.WriteLine(volume.ToString(CultureInfo.InvariantCulture) + "|" + encodedMessage);
            worker.StandardInput.Flush();
        }
    }
}
