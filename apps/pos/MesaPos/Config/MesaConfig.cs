// MESA POS — Supabase connection config
// Loaded from config.json next to the executable (edit that file; it is
// NOT committed to git — it holds your project's anon key).
using System.IO;
using System.Text.Json;

namespace MesaPos;

public sealed class MesaConfig
{
    public string SupabaseUrl { get; set; } = "";
    public string SupabaseKey { get; set; } = "";

    public static MesaConfig Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "config.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                "config.json not found. Create it next to MesaPos.exe with:\n" +
                "{\n  \"SupabaseUrl\": \"https://YOUR-PROJECT.supabase.co\",\n  \"SupabaseKey\": \"sb_publishable_...\"\n}");
        }
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<MesaConfig>(json) ?? throw new InvalidDataException("config.json is empty or malformed");
    }
}
