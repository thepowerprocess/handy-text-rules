// Handy transcription hook: runs the rules in rules.txt, top to bottom, over the text read
// from stdin and writes the result to stdout. Build and install with build.ps1.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal static class TextRules
{
    private enum Kind
    {
        Replace, // swaps words and leaves spacing and punctuation alone
        Attach,  // hugs the previous word: . , : ; ? !
        Open,    // hugs the next word
        Close,   // hugs the previous word, keeps a sentence ender before it
        Join,    // hugs both words
        Break,   // line breaks
        Pattern  // regular expression
    }

    [System.Flags]
    private enum Mark
    {
        None = 0,
        Symbol = 1,         // inserted by a spacing rule, so later rules don't trim it away
        Literal = 2,        // kept by "literal", so later word rules leave it alone
        CapitalizeNext = 4  // the next word starts a sentence or line
    }

    private sealed class Rule
    {
        public readonly Kind Kind;
        public readonly Regex Matcher;
        public readonly string Replacement;

        public Rule(Kind kind, Regex matcher, string replacement)
        {
            Kind = kind;
            Matcher = matcher;
            Replacement = replacement;
        }
    }

    /// <summary>The text being rewritten, with a mark on each character.</summary>
    private sealed class Draft
    {
        private readonly StringBuilder chars = new StringBuilder();
        private readonly List<Mark> marks = new List<Mark>();

        public void Append(string text, Mark mark)
        {
            chars.Append(text);
            marks.AddRange(Enumerable.Repeat(mark, text.Length));
        }

        public void Append(Draft source, int start, int end, Mark extra)
        {
            for (int i = start; i < end; i++)
            {
                chars.Append(source.chars[i]);
                marks.Add(source.marks[i] | extra);
            }
        }

        public void MarkLast(Mark mark)
        {
            marks[marks.Count - 1] |= mark;
        }

        public bool HasMark(Group span, Mark mark)
        {
            return Enumerable.Range(span.Index, span.Length).Any(i => (marks[i] & mark) != 0);
        }

        public bool CanTrim(int index, char[] trimmed)
        {
            return (marks[index] & Mark.Symbol) == 0 && trimmed.Contains(chars[index]);
        }

        public void TrimEnd(char[] trimmed)
        {
            while (chars.Length > 0 && CanTrim(chars.Length - 1, trimmed))
            {
                chars.Length--;
                marks.RemoveAt(marks.Count - 1);
            }
        }

        public override string ToString()
        {
            return chars.ToString();
        }

        // Done last, so it reaches the right word even after later rules have changed the text.
        public string ToCapitalizedString()
        {
            StringBuilder result = new StringBuilder(chars.ToString());
            bool capitalize = false;
            for (int i = 0; i < result.Length; i++)
            {
                if (capitalize && char.IsLetterOrDigit(result[i]))
                {
                    result[i] = char.ToUpperInvariant(result[i]);
                    capitalize = false;
                }
                if ((marks[i] & Mark.CapitalizeNext) != 0)
                    capitalize = true;
            }
            return result.ToString();
        }
    }

    // Read from the hook's folder on every run. Without it, nothing is changed.
    private const string RulesFileName = "rules.txt";

    private const RegexOptions MatchOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // "a comma" or "the period" is someone talking about the word, not dictating it.
    private static readonly Regex TrailingArticle = new Regex(@"(?<![\w'-])(?:a|an|the)[ \t]+$", MatchOptions);

    // The speech model adds its own punctuation around command words, e.g. "test, colon, period".
    private static readonly char[] Nothing = new char[0];
    private static readonly char[] Blank = " \t".ToCharArray();
    private static readonly char[] ModelPunctuation = ",.;:!?".ToCharArray();
    private static readonly char[] ModelPunctuationAndSpace = ",.;:!? \t".ToCharArray();
    private static readonly char[] BeforeClose = " \t,;:".ToCharArray();

    private static char[] TrimmedBefore(Kind kind)
    {
        switch (kind)
        {
            case Kind.Attach:
            case Kind.Join: return ModelPunctuationAndSpace;
            case Kind.Close: return BeforeClose;
            case Kind.Break: return Blank;
            default: return Nothing;
        }
    }

    private static char[] TrimmedAfter(Kind kind)
    {
        switch (kind)
        {
            case Kind.Attach: return ModelPunctuation;
            case Kind.Open:
            case Kind.Join:
            case Kind.Break: return ModelPunctuationAndSpace;
            default: return Nothing;
        }
    }

    private static string ReadRulesText()
    {
        string path = Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, RulesFileName);
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : string.Empty;
    }

    /// <summary>Returns the rules in file order. Lines that don't fit the format are skipped.</summary>
    private static List<Rule> ParseRules(string text)
    {
        List<Rule> rules = new List<Rule>();
        Kind? section = null;

        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;

            // A regex rule can also start with "[" and end with "]", but it contains "=".
            if (line[0] == '[' && line[line.Length - 1] == ']' && line.IndexOf('=') < 0)
            {
                section = ParseSection(line);
                continue;
            }

            if (section == null)
                continue;

            Rule rule = section.Value == Kind.Pattern ? ParsePatternRule(line) : ParseWordRule(section.Value, line);
            if (rule != null)
                rules.Add(rule);
        }
        return rules;
    }

    private static Kind? ParseSection(string header)
    {
        switch (header.ToLowerInvariant())
        {
            case "[replace]": return Kind.Replace;
            case "[attach]": return Kind.Attach;
            case "[open]": return Kind.Open;
            case "[close]": return Kind.Close;
            case "[join]": return Kind.Join;
            case "[break]": return Kind.Break;
            case "[regex]": return Kind.Pattern;
            default: return null;
        }
    }

    // "spoken words, other spoken words = replacement"
    private static Rule ParseWordRule(Kind kind, string line)
    {
        // Split at the first "=", so "=" itself can be a symbol.
        int equals = line.IndexOf('=');
        if (equals < 0)
            return null;

        string replacement = Unescape(line.Substring(equals + 1).Trim());
        string[] phrases = line.Substring(0, equals).Split(',')
            .Select(phrase => NormalizePhrase(phrase))
            .Where(phrase => phrase.Length > 0)
            .ToArray();
        if (replacement.Length == 0 || phrases.Length == 0)
            return null;

        // [replace] swaps every time; the spacing kinds also understand "literal".
        string prefix = kind == Kind.Replace ? string.Empty : @"(?<literal>literal,?[ \t]+)?";
        return new Rule(kind, BuildPhrasePattern(phrases, prefix), replacement);
    }

    // "pattern => replacement", where an empty replacement removes the match.
    private static Rule ParsePatternRule(string line)
    {
        int arrow = line.IndexOf("=>", System.StringComparison.Ordinal);
        if (arrow <= 0)
            return null;

        try
        {
            Regex matcher = new Regex(line.Substring(0, arrow).Trim(), MatchOptions);
            return new Rule(Kind.Pattern, matcher, Unescape(line.Substring(arrow + 2).Trim()));
        }
        catch (System.ArgumentException)
        {
            return null;
        }
    }

    private static string Unescape(string symbol)
    {
        return Regex.Replace(symbol, @"\\([nts\\])", match =>
        {
            switch (match.Groups[1].Value)
            {
                case "n": return "\n";
                case "t": return "\t";
                case "s": return " ";
                default: return "\\";
            }
        });
    }

    private static string NormalizePhrase(string phrase)
    {
        return string.Join(" ", phrase.Split(new[] { ' ', '\t', '-' }, System.StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Matches any of the phrases as whole words, capturing the phrase as "command".</summary>
    private static Regex BuildPhrasePattern(IEnumerable<string> phrases, string prefix)
    {
        // Longest first, so a phrase wins over a shorter one that starts the same way.
        string alternatives = string.Join("|", phrases
            .OrderByDescending(phrase => phrase.Length)
            .Select(phrase => string.Join("[ -]", phrase.Split(' ').Select(word => Regex.Escape(word)))));

        return new Regex(@"(?<![\w'-])" + prefix + "(?<command>" + alternatives + @")(?![\w'-])", MatchOptions);
    }

    private static Draft Apply(Rule rule, Draft input)
    {
        string source = input.ToString();
        Draft output = new Draft();
        bool isWordRule = rule.Kind != Kind.Pattern;
        bool isSpacingRule = isWordRule && rule.Kind != Kind.Replace;
        int copied = 0;

        foreach (Match match in rule.Matcher.Matches(source))
        {
            Group command = match.Groups["command"];

            // Skip anything an earlier trim already removed, and words kept by "literal".
            if (match.Index < copied || (isWordRule && input.HasMark(command, Mark.Literal)))
                continue;

            if (isSpacingRule && match.Groups["literal"].Success)
            {
                output.Append(input, copied, match.Index, Mark.None);
                output.Append(input, command.Index, command.Index + command.Length, Mark.Literal);
                copied = match.Index + match.Length;
                continue;
            }

            if (isSpacingRule && TrailingArticle.IsMatch(source.Substring(0, match.Index)))
                continue;

            output.Append(input, copied, match.Index, Mark.None);
            output.TrimEnd(TrimmedBefore(rule.Kind));
            AppendReplacement(output, rule, match);

            copied = match.Index + match.Length;
            char[] trimmedAfter = TrimmedAfter(rule.Kind);
            while (copied < source.Length && input.CanTrim(copied, trimmedAfter))
                copied++;
        }

        output.Append(input, copied, source.Length, Mark.None);
        return output;
    }

    private static void AppendReplacement(Draft output, Rule rule, Match match)
    {
        string replacement = rule.Replacement;

        if (rule.Kind == Kind.Pattern)
        {
            output.Append(match.Result(replacement), Mark.None);
        }
        else if (rule.Kind == Kind.Replace)
        {
            // "Carrot" becomes "Apple", but a replacement with its own capitals is used as written.
            if (char.IsUpper(match.Value[0]) && !replacement.Any(char.IsUpper))
                replacement = char.ToUpperInvariant(replacement[0]) + replacement.Substring(1);
            output.Append(replacement, Mark.None);
        }
        else
        {
            output.Append(replacement, Mark.Symbol);
            if (rule.Kind == Kind.Break ||
                (rule.Kind == Kind.Attach && (replacement == "." || replacement == "?" || replacement == "!")))
                output.MarkLast(Mark.CapitalizeNext);
        }
    }

    private static void Main()
    {
        UTF8Encoding utf8 = new UTF8Encoding(false);
        string input;
        using (StreamReader reader = new StreamReader(System.Console.OpenStandardInput(), utf8))
            input = reader.ReadToEnd();

        Draft draft = new Draft();
        draft.Append(input, Mark.None);
        foreach (Rule rule in ParseRules(ReadRulesText()))
            draft = Apply(rule, draft);

        string result = draft.ToCapitalizedString();

        // Handy drops one trailing newline, so double it to keep a dictated "new line".
        if (result.EndsWith("\n"))
            result += "\n";

        byte[] bytes = utf8.GetBytes(result);
        using (Stream stdout = System.Console.OpenStandardOutput())
            stdout.Write(bytes, 0, bytes.Length);
    }
}
