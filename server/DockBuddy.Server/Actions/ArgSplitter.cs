using System.Text;

namespace DockBuddy.Server.Actions;

/// <summary>Splits script arguments on spaces, keeping "quoted text" together.</summary>
public static class ArgSplitter
{
    public static List<string> Split(string args)
    {
        var list = new List<string>();
        var cur = new StringBuilder();
        bool quoted = false, any = false;
        foreach (var c in args)
        {
            if (c == '"') { quoted = !quoted; any = true; }
            else if (c == ' ' && !quoted)
            {
                if (any) list.Add(cur.ToString());
                cur.Clear();
                any = false;
            }
            else { cur.Append(c); any = true; }
        }
        if (any) list.Add(cur.ToString());
        return list;
    }
}
