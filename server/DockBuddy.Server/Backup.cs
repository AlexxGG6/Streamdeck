using System.IO.Compression;
using System.Text.RegularExpressions;

namespace DockBuddy.Server;

/// <summary>Whole-deck backup (pages and icons, never the token) as a zip.</summary>
public static class Backup
{
    private static readonly Regex Allowed = new(@"^(deck\.json|pages/[A-Za-z0-9]{1,32}\.json|icons/[A-Za-z0-9]{1,32}\.png)$");

    public static void Export(ConfigStore store, string file)
    {
        File.Delete(file);
        using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        void Add(string name)
        {
            var path = Path.Combine(store.ConfigDir, name);
            if (File.Exists(path) && Allowed.IsMatch(name)) zip.CreateEntryFromFile(path, name);
        }
        Add("deck.json");
        foreach (var dir in new[] { "pages", "icons" })
        {
            var full = Path.Combine(store.ConfigDir, dir);
            if (Directory.Exists(full))
                foreach (var f in Directory.GetFiles(full)) Add(dir + "/" + Path.GetFileName(f));
        }
    }

    /// <summary>Reads a backup into a temporary folder; nothing changes until Apply.</summary>
    public static (string Dir, Deck Deck) Read(string file)
    {
        var dir = Directory.CreateTempSubdirectory("dockbuddy").FullName;
        using (var zip = ZipFile.OpenRead(file))
            foreach (var e in zip.Entries.Where(e => Allowed.IsMatch(e.FullName) && e.Length < 5_000_000))
            {
                var path = Path.Combine(dir, e.FullName);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                e.ExtractToFile(path, true);
            }
        if (!File.Exists(Path.Combine(dir, "deck.json"))) throw new InvalidDataException("Not a DockBuddy backup");
        var deck = new ConfigStore(dir).Deck;
        if (File.Exists(Path.Combine(dir, "deck.json.bak"))) throw new InvalidDataException("The backup is damaged");
        return (dir, deck);
    }

    /// <summary>Replaces the deck, saving the current one next to it first.</summary>
    public static void Apply(ConfigStore store, string dir, Deck deck)
    {
        Export(store, Path.Combine(store.ConfigDir, "before-import.zip"));
        var icons = Path.Combine(dir, "icons");
        if (Directory.Exists(icons))
        {
            Directory.CreateDirectory(store.IconsDir);
            foreach (var f in Directory.GetFiles(icons)) File.Copy(f, Path.Combine(store.IconsDir, Path.GetFileName(f)), true);
        }
        store.SaveDeck(deck);
    }
}
