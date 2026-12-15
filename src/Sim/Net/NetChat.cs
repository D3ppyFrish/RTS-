using System;
using System.Text;

namespace Rts.Sim.Net;

/// <summary>A chat message: the peer that sent it, the name it gave, and what it said.</summary>
public readonly record struct ChatLine(int Peer, string Name, string Text);

/// <summary>
/// Talking in a networked match (issue #396), in the lobby and during play. A message is its own line on the link,
/// <c>chat NAME TEXT</c>, beside the lockstep turns but never part of them: it is not a command, does not wait for a
/// turn, and leaves the simulation alone, so it goes through while the match waits or is paused.
/// </summary>
public static class NetChat
{
    /// <summary>The most letters a message keeps.</summary>
    public const int MaxLength = 160;

    private const string Prefix = "chat ";

    /// <summary>
    /// A message as it travels: one line, no control characters (a tab or line break is a space), runs of spaces
    /// made one, trimmed, and at most <see cref="MaxLength"/> letters. Empty when nothing is left.
    /// </summary>
    public static string Clean(string text)
    {
        var sb = new StringBuilder(Math.Min(text.Length, MaxLength));
        bool space = false;
        foreach (char ch in text)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                space = sb.Length > 0;
                continue;
            }
            if (space)
            {
                if (sb.Length + 1 >= MaxLength) break;
                sb.Append(' ');
                space = false;
            }
            if (sb.Length >= MaxLength) break;
            // A letter outside the basic plane takes two chars: keep both or neither.
            if (char.IsHighSurrogate(ch) && sb.Length + 2 > MaxLength) break;
            sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>The line that says <paramref name="text"/> as <paramref name="name"/>, or null when it says nothing.</summary>
    public static string? Format(string name, string text)
    {
        string clean = Clean(text);
        return clean.Length == 0 ? null : Prefix + TcpHost.Clean(name) + " " + clean;
    }

    /// <summary>Reads a chat line (see <see cref="Format"/>) that came from <paramref name="from"/>; false for any other message.</summary>
    public static bool TryRead(int from, string message, out ChatLine line)
    {
        line = default;
        if (!message.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        int space = message.IndexOf(' ', Prefix.Length);
        if (space < 0) return false;
        string name = TcpHost.Clean(message[Prefix.Length..space]);
        string text = Clean(message[(space + 1)..]);
        if (text.Length == 0) return false;
        line = new ChatLine(from, name, text);
        return true;
    }
}
