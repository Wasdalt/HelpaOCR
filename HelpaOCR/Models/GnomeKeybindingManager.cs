using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace HelpaOCR.Models;

public static class GnomeKeybindingManager
{
    private const string MediaKeysSchema = "org.gnome.settings-daemon.plugins.media-keys";
    private const string CustomKeybindingSchema = "org.gnome.settings-daemon.plugins.media-keys.custom-keybinding";
    private const string HelpaOcrBindingPath = "/org/gnome/settings-daemon/plugins/media-keys/custom-keybindings/helpaocr/";
    private const string BindingName = "HelpaOCR";

    public static bool IsSupported()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            return false;
        }

        string? desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP");
        if (string.IsNullOrEmpty(desktop) ||
            !desktop.Contains("GNOME", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return TryRunGsettings(["get", MediaKeysSchema, "custom-keybindings"], out _);
    }

    public static string ConvertToGnomeBinding(string combination)
    {
        if (string.IsNullOrWhiteSpace(combination))
        {
            return string.Empty;
        }

        var parts = combination.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var modifiers = new List<string>();
        string? mainKey = null;

        foreach (string raw in parts)
        {
            switch (raw.ToLowerInvariant())
            {
                case "leftctrl":
                case "rightctrl":
                case "ctrl":
                case "control":
                    AddUnique(modifiers, "<Control>");
                    break;
                case "leftalt":
                case "rightalt":
                case "alt":
                    AddUnique(modifiers, "<Alt>");
                    break;
                case "leftshift":
                case "rightshift":
                case "shift":
                    AddUnique(modifiers, "<Shift>");
                    break;
                case "lwin":
                case "rwin":
                case "super":
                case "meta":
                    AddUnique(modifiers, "<Super>");
                    break;
                default:
                    mainKey = NormalizeKeyToken(raw);
                    break;
            }
        }

        if (modifiers.Count == 0 || string.IsNullOrEmpty(mainKey))
        {
            return string.Empty;
        }

        return string.Concat(modifiers) + mainKey;
    }

    public static bool SyncShortcut(string combination, out string? error)
    {
        error = null;
        if (!IsSupported())
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(combination))
        {
            RemoveCustomKeybinding();
            return true;
        }

        string gnomeBinding = ConvertToGnomeBinding(combination);
        if (string.IsNullOrEmpty(gnomeBinding))
        {
            error = "Комбинация должна содержать модификатор (Ctrl/Alt/Shift/Super) и клавишу.";
            return false;
        }

        if (!TryRunGsettings(["get", MediaKeysSchema, "custom-keybindings"], out string rawList))
        {
            error = "Не удалось прочитать настройки горячих клавиш GNOME.";
            return false;
        }

        var paths = ParseGVariantStringArray(rawList);
        if (!paths.Contains(HelpaOcrBindingPath, StringComparer.Ordinal))
        {
            paths.Add(HelpaOcrBindingPath);
            string serialized = FormatGVariantStringArray(paths);
            if (!TryRunGsettings(["set", MediaKeysSchema, "custom-keybindings", serialized], out _))
            {
                error = "Не удалось зарегистрировать слот горячей клавиши в GNOME.";
                return false;
            }
        }

        string exePath = Environment.ProcessPath
            ?? Path.Combine(ProjectPathProvider.CurrentDirectory, "HelpaOCR");
        string command = $"\"{exePath}\" --capture";

        string targetSchema = $"{CustomKeybindingSchema}:{HelpaOcrBindingPath}";
        bool ok =
            TryRunGsettings(["set", targetSchema, "name", BindingName], out _) &&
            TryRunGsettings(["set", targetSchema, "command", command], out _) &&
            TryRunGsettings(["set", targetSchema, "binding", gnomeBinding], out _);

        if (!ok)
        {
            error = "Не удалось записать параметры горячей клавиши в GNOME.";
            return false;
        }

        return true;
    }

    public static void RemoveCustomKeybinding()
    {
        if (!IsSupported())
        {
            return;
        }

        if (TryRunGsettings(["get", MediaKeysSchema, "custom-keybindings"], out string rawList))
        {
            var paths = ParseGVariantStringArray(rawList);
            if (paths.RemoveAll(p => string.Equals(p, HelpaOcrBindingPath, StringComparison.Ordinal)) > 0)
            {
                TryRunGsettings(["set", MediaKeysSchema, "custom-keybindings", FormatGVariantStringArray(paths)], out _);
            }
        }

        string targetSchema = $"{CustomKeybindingSchema}:{HelpaOcrBindingPath}";
        TryRunGsettings(["reset", targetSchema, "name"], out _);
        TryRunGsettings(["reset", targetSchema, "command"], out _);
        TryRunGsettings(["reset", targetSchema, "binding"], out _);
    }

    private static void AddUnique(List<string> list, string item)
    {
        if (!list.Contains(item, StringComparer.Ordinal))
        {
            list.Add(item);
        }
    }

    private static string NormalizeKeyToken(string token)
    {
        if (token.Length == 2 && (token[0] == 'D' || token[0] == 'd') && char.IsDigit(token[1]))
        {
            return token[1].ToString();
        }

        if (token.StartsWith("NumPad", StringComparison.OrdinalIgnoreCase) && token.Length == 7 && char.IsDigit(token[6]))
        {
            return $"KP_{token[6]}";
        }

        if ((token[0] == 'F' || token[0] == 'f') && int.TryParse(token[1..], out int fNum) && fNum is >= 1 and <= 24)
        {
            return $"F{fNum}";
        }

        return token.ToLowerInvariant() switch
        {
            "space" => "space",
            "printscreen" or "snapshot" or "print" => "Print",
            "insert" => "Insert",
            "delete" => "Delete",
            "home" => "Home",
            "end" => "End",
            "pageup" or "prior" => "Page_Up",
            "pagedown" or "next" => "Page_Down",
            "oemtilde" => "grave",
            "oemminus" => "minus",
            "oemplus" => "equal",
            _ => token.ToLowerInvariant()
        };
    }

    private static List<string> ParseGVariantStringArray(string raw)
    {
        var result = new List<string>();
        string trimmed = raw.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("@as", StringComparison.Ordinal))
        {
            return result;
        }

        int start = trimmed.IndexOf('[');
        int end = trimmed.LastIndexOf(']');
        if (start < 0 || end <= start)
        {
            return result;
        }

        string inner = trimmed[(start + 1)..end];
        foreach (string item in inner.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string unquoted = item.Trim().Trim('\'', '"');
            if (!string.IsNullOrEmpty(unquoted))
            {
                result.Add(unquoted);
            }
        }

        return result;
    }

    private static string FormatGVariantStringArray(List<string> paths)
    {
        if (paths.Count == 0)
        {
            return "@as []";
        }

        return "[" + string.Join(", ", paths.Select(p => $"'{p}'")) + "]";
    }

    private static bool TryRunGsettings(IReadOnlyList<string> args, out string stdout)
    {
        stdout = string.Empty;
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "gsettings",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (string arg in args)
            {
                startInfo.ArgumentList.Add(arg);
            }

            using var process = Process.Start(startInfo);
            if (process == null)
            {
                return false;
            }

            stdout = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
