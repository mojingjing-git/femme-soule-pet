using System.Text.Json;
using Microsoft.Win32;

namespace JiuguiPet;

internal sealed class PetSettings
{
    public int PetSize { get; set; } = DefaultSizeForPrimaryScreen();

    private static int DefaultSizeForPrimaryScreen()
    {
        try
        {
            int h = Screen.PrimaryScreen?.Bounds.Height ?? 1080;
            return Math.Clamp((int)Math.Round(h * 0.145), 180, 300);
        }
        catch { return 200; }
    }
    public int TargetFps { get; set; } = 12; // 12 = 1拍2, 8 = 1拍3, 6 = 1拍4, 0 = manifest default
    public bool ClickThrough { get; set; } = false;
    public bool HideOnFullscreen { get; set; } = true;
    public bool AllowWindowPerch { get; set; } = true;
    public bool AutoBehavior { get; set; } = true;
    public bool AvoidCursor { get; set; } = false;
    public bool SoundEnabled { get; set; } = true;
    public byte Opacity { get; set; } = 255;
    public int PreferredMonitor { get; set; } = 0;

    private static readonly string ConfigDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JiuguiPet");
    private static readonly string ConfigPath = Path.Combine(ConfigDir, "settings.json");

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "JiuguiPet";

    public static PetSettings Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var loaded = JsonSerializer.Deserialize<PetSettings>(json);
                if (loaded != null)
                {
                    loaded.PetSize = Math.Clamp(loaded.PetSize, 100, 480);
                    loaded.Opacity = Math.Clamp(loaded.Opacity, (byte)80, (byte)255);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to defaults on corrupted config
        }
        return new PetSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json);
        }
        catch
        {
            // Non-fatal persistence failure
        }
    }

    public static bool IsAutoStartEnabled()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
            return key?.GetValue(RunValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static void SetAutoStart(bool enable)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key == null) return;
            if (enable)
            {
                string? exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath))
                {
                    key.SetValue(RunValueName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(RunValueName, false);
            }
        }
        catch
        {
            // Ignore registry permission issues
        }
    }
}
