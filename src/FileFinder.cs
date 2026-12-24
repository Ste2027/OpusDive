using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace OpusDive;

/// <summary>"Where is last week's history PDF?": asks the search index of Windows, which also knows the words inside documents. Reads only, opens nothing.</summary>
static partial class FileFinder
{
    public sealed record Found(string Path, DateTime Changed, bool ByName);
    public sealed record Query(string[] Words, string[] Endings, DateTime? From, DateTime? To, bool Folder);

    static readonly (string Pattern, string[] Endings)[] Kinds =
    [
        (@"pdfs?", ["pdf"]), (@"word|document[oi]?|documents?|relazion[ei]|tem[ai]|letter[ae]", ["docx", "doc", "odt", "pdf", "txt", "rtf", "md"]), (@"excel|fogl(io|i)( di calcolo)?|spreadsheets?|tabell[ae]", ["xlsx", "xls", "ods", "csv"]),
        (@"powerpoint|presentazion[ei]|slides?|presentations?", ["pptx", "ppt", "odp"]), (@"screenshots?|schermat[ae]", ["png", "jpg"]), (@"foto|immagin[ei]|photos?|pictures?|images?", ["jpg", "jpeg", "png", "heic", "webp", "gif", "bmp"]),
        (@"video|filmat[oi]|videos", ["mp4", "mkv", "mov", "avi", "webm"]), (@"canzon[ei]|audio|mp3|songs?|registrazion[ei]", ["mp3", "wav", "flac", "m4a", "ogg", "flp"]), (@"zip|archivi[oi]?|archives?", ["zip", "rar", "7z"]),
        (@"blend|blender", ["blend"]), (@"cartell[ae]|folders?", []), (@"file|files", []),
    ];

    [GeneratedRegex(@"^(ok |claude |opus )*(dov'?[eè]'?|dove (sta|stanno|sono|si trova|ho messo|ho salvato|è finit[oa]|sono finit[ie])|trova(mi)?|cerca(mi)?|where (is|are|did i (put|save))|find( me)?|look for) (?<what>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Asking();
    // Somebody else's files, or more than finding.
    [GeneratedRegex(@"\b(su|in|on) (internet|google|youtube|rete|drive|github|spotify|steam|the web)\b|\be (poi )?(apri|aprilo|aprila|manda|invia|copia|sposta|elimina|stampa|leggi|riassumi|dimmi|scrivi|mett\w+)\b|\band (then )?(open|send|copy|move|delete|print|read|tell|write|put)\b|\b(online|sito|web)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex More();
    static readonly HashSet<string> Small = new(StringComparer.OrdinalIgnoreCase)
    { "il","lo","la","i","gli","le","l","un","uno","una","di","del","dello","della","dei","degli","delle","da","dal","dalla","in","nel","nella","su","sul","sulla","con","per","a","al","alla","che","mio","mia","miei","mie","quel","quello","quella","e","ed","è","ho","fatto","fatta","scritto","scaricato","salvato","creato","chiamato","chiamata","nome","si","sta","mi",
      "the","my","a","an","of","for","from","about","with","that","i","called","named","made","wrote","downloaded","saved","and","to","on","at","is" };

    /// <summary>A plain question for a file of one's own, or null: "find a flight" is none.</summary>
    public static Query? Parse(string request, DateTime now)
    {
        string s = request.Trim().TrimEnd('?', '.', '!', ' ').Replace('’', '\'');
        if (Asking().Match(s) is not { Success: true } m || More().IsMatch(s)) return null;
        return Of(m.Groups["what"].Value, now) is { } q && (q.Kind || Regex.IsMatch(s, @"\.\w{2,5}$")) ? q.Query : null;
    }

    /// <summary>Words, kinds and times taken out of a phrase.</summary>
    public static (Query Query, bool Kind) Of(string what, DateTime now)
    {
        what = " " + what.Replace('\'', ' ') + " ";
        DateTime? from = null, to = null;
        DateTime day = now.Date, week = day.AddDays(-(((int)day.DayOfWeek + 6) % 7)), month = new(day.Year, day.Month, 1);
        void When(string pattern, DateTime? a, DateTime? b) { var r = new Regex(@"\b(" + pattern + @")\b", RegexOptions.IgnoreCase); if (from == null && to == null && r.IsMatch(what)) { (from, to) = (a, b); what = r.Replace(what, " "); } }
        When("(della |la |dell'?altra )?settimana (scorsa|passata)|(la )?scorsa settimana|last week( s)?", week.AddDays(-7), week);
        When("(di )?questa settimana|this week( s)?", week, null);
        When("(del |il )?mese (scorso|passato)|(lo )?scorso mese|last month( s)?", month.AddMonths(-1), month);
        When("(di )?questo mese|this month( s)?", month, null);
        When("(dell )?(l )?anno (scorso|passato)|last year( s)?", new(day.Year - 1, 1, 1), new(day.Year, 1, 1));
        When("(di )?(l )?altro ieri", day.AddDays(-2), day.AddDays(-1));
        When("(di )?ieri( sera)?|yesterday( s)?", day.AddDays(-1), day);
        When("(di )?(oggi|stamattina|stasera)|today( s)?|this morning", day, null);
        string[]? endings = null; bool folder = false, kind = false;
        foreach (var (pattern, list) in Kinds)
        {
            var r = new Regex(@"\b(" + pattern + @")\b", RegexOptions.IgnoreCase);
            if (!r.IsMatch(what)) continue;
            kind = true;
            if (pattern.StartsWith("cartell")) folder = true;
            // "Il documento pdf": the first, narrower kind counts. A kind such as "tema" stays a word to look for as well.
            if (endings == null && list.Length > 0) endings = list;
            what = Regex.Replace(what, @"\b(" + pattern.Replace("|relazion[ei]|tem[ai]|letter[ae]", "").Replace("|registrazion[ei]", "").Replace("|tabell[ae]", "") + @")\b", " ", RegexOptions.IgnoreCase);
        }
        var words = Regex.Matches(what, @"[\p{L}\p{N}]+").Select(x => x.Value).Where(w => !Small.Contains(w) && w.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToArray();
        return (new(words, endings ?? [], from, to, folder), kind);
    }

    /// <summary>Endings differ between the question and the name: "verifiche" and "verifica".</summary>
    static string Stem(string w) => w.Length > 4 && "aeio".Contains(char.ToLowerInvariant(w[^1])) ? w[..^1] : w;

    internal static string Sql(Query q, bool all)
    {
        var sql = new StringBuilder("SELECT TOP 80 System.ItemUrl, System.DateModified FROM SYSTEMINDEX WHERE SCOPE='file:'");
        sql.Append(q.Folder ? " AND System.ItemType = 'Directory'" : " AND System.ItemType <> 'Directory'");
        // Only letters and digits get here, so nothing can break out of the quotes.
        if (q.Words.Length > 0) sql.Append(" AND (").AppendJoin(all ? " AND " : " OR ", q.Words.Select(Stem).Select(w => $"(System.FileName LIKE '%{w}%' OR CONTAINS(System.Search.Contents,'\"{w}*\"'))")).Append(')');
        if (q.Endings.Length > 0) sql.Append(" AND (").AppendJoin(" OR ", q.Endings.Select(e => $"System.ItemType = '.{e}'")).Append(')');
        if (q.From is { } a) sql.Append($" AND System.DateModified >= '{a.ToUniversalTime():yyyy-MM-dd HH:mm:ss}'");
        if (q.To is { } b) sql.Append($" AND System.DateModified < '{b.ToUniversalTime():yyyy-MM-dd HH:mm:ss}'");
        return sql.Append(" ORDER BY System.DateModified DESC").ToString();
    }

    [GeneratedRegex(@"\\(AppData|node_modules|\.[^\\]+|bin|obj|__pycache__|\$[^\\]*)\\", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();

    /// <summary>The best files, at most `most`. Names count more than contents, new files more than old ones.</summary>
    public static List<Found> Search(Query q, int most = 5)
    {
        if (q.Words.Length == 0 && q.Endings.Length == 0 && q.From == null) return [];
        foreach (bool all in q.Words.Length > 1 ? new[] { true, false } : [true])
        {
            var work = Task.Run(() => Ask(Sql(q, all)));
            var names = all ? Task.Run(() => Names(q)) : Task.FromResult(new List<Found>());
            bool told = false;
            // Without the index there are still the names.
            try { told = work.Wait(6000); } catch (AggregateException) when (names.Result.Count > 0) { }
            if (!told && names.Result.Count == 0) throw new InvalidOperationException(Lang.T("la ricerca di Windows non risponde", "the search of Windows does not answer"));
            int Hits(string path) => q.Words.Select(Stem).Count(w => Path.GetFileName(path).Contains(w, StringComparison.CurrentCultureIgnoreCase));
            var hits = (told ? work.Result : []).Concat(names.Result).DistinctBy(f => f.Path.ToLowerInvariant()).Where(f => !Noise().IsMatch(f.Path) && !Blocked.Own(f.Path) && (File.Exists(f.Path) || Directory.Exists(f.Path)))
                .OrderByDescending(f => Hits(f.Path)).ThenByDescending(f => f.Changed).Take(most).Select(f => f with { ByName = Hits(f.Path) > 0 }).ToList();
            if (hits.Count > 0) return hits;
        }
        return [];
    }

    /// <summary>Files whose name holds all the words, straight from the user's own folders: Windows does not index every one of them. At most two seconds.</summary>
    static List<Found> Names(Query q)
    {
        var found = new List<Found>();
        if (q.Words.Length == 0) return found;
        var stems = q.Words.Select(Stem).ToArray();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos }
            .Select(Environment.GetFolderPath).Append(Path.Combine(home, "Downloads")).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
        Parallel.ForEach(roots, new ParallelOptions { MaxDegreeOfParallelism = 3 }, root =>
        {
            var files = new System.IO.Enumeration.FileSystemEnumerable<Found>(root, (ref System.IO.Enumeration.FileSystemEntry e) => new(e.ToFullPath(), e.LastWriteTimeUtc.LocalDateTime, true),
                new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 7, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System })
            {
                ShouldRecursePredicate = (ref System.IO.Enumeration.FileSystemEntry e) => clock.ElapsedMilliseconds < 2000 && !(e.FileName.StartsWith(".") || e.FileName is "node_modules" or "bin" or "obj" or "AppData" or "__pycache__"),
                ShouldIncludePredicate = (ref System.IO.Enumeration.FileSystemEntry e) =>
                {
                    if (e.IsDirectory != q.Folder) return false;
                    foreach (string w in stems) if (!e.FileName.Contains(w, StringComparison.CurrentCultureIgnoreCase)) return false;
                    return true;
                },
            };
            foreach (var f in files)
            {
                if (clock.ElapsedMilliseconds > 2000) break;
                if (q.Endings.Length > 0 && !q.Endings.Contains(Path.GetExtension(f.Path).TrimStart('.').ToLowerInvariant()) || q.From is { } a && f.Changed < a || q.To is { } b && f.Changed >= b) continue;
                lock (found) if (found.Count < 200) found.Add(f);
            }
        });
        return found;
    }

    static List<Found> Ask(string sql, Dictionary<string, string>? texts = null)
    {
        var list = new List<Found>();
        try
        {
            dynamic c = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection", true)!)!;
            c.Open("Provider=Search.CollatorDSO;Extended Properties=\"Application=Windows\"");
            try
            {
                dynamic r = c.Execute(sql);
                for (; !r.EOF; r.MoveNext())
                    if (r.Fields[0].Value is string url && url.StartsWith("file:"))
                    {
                        string path = url[5..].TrimStart('/').Replace('/', '\\');
                        list.Add(new(path, r.Fields[1].Value is DateTime t ? DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime() : default, false));
                        if (texts != null && r.Fields[2].Value is string about) { about = Regex.Replace(about, @"\s+", " ").Trim(); texts[path] = about.Length > 260 ? about[..260] : about; }
                    }
            }
            finally { c.Close(); }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        { throw new InvalidOperationException(Lang.T("la ricerca di Windows è spenta o non risponde", "the search of Windows is off or does not answer")); }
        return list;
    }

    /// <summary>What was found last: only these can be shown in a folder window.</summary>
    static List<Found> _last = [];

    /// <summary>A list for the person or for Claude, with numbers for `reveal`.</summary>
    public static string List(List<Found> found)
    {
        (_last, _listed) = (found, Environment.TickCount64);
        return Lines(found);
    }

    /// <summary>The same list without making it the one that "open the first" means.</summary>
    public static string Lines(List<Found> found) => string.Join('\n', found.Select((f, i) => $"{i + 1}. {Path.GetFileName(f.Path)}  ({f.Changed:dd/MM/yyyy}, {Short(Path.GetDirectoryName(f.Path) ?? "")})"));

    static readonly string[] Texts = ["pdf", "docx", "doc", "odt", "txt", "rtf", "md", "pptx", "xlsx"];

    /// <summary>
    /// Files that may fit a question about their meaning, each with the beginning of its text as the search of Windows keeps it. Those with the words
    /// come first, then the newest of that kind. An excerpt that looks like it holds a secret stays here.
    /// </summary>
    public static List<(Found File, string Text)> Candidates(Query q, int most)
    {
        if (q.Endings.Length == 0) q = q with { Endings = Texts };
        List<Found> hits;
        try { hits = q.Words.Length > 0 ? Search(q, 15) : []; } catch (InvalidOperationException) { hits = []; }
        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var all = Ask(Sql(q with { Words = [] }, true).Replace("TOP 80 ", "TOP 200 ").Replace(" FROM SYSTEMINDEX", ", System.Search.AutoSummary FROM SYSTEMINDEX"), texts);
        return [.. hits.Concat(all).DistinctBy(f => f.Path.ToLowerInvariant()).Where(f => !Noise().IsMatch(f.Path) && !Blocked.Named(f.Path) && File.Exists(f.Path)).Take(most)
            .Select(f => (f, texts.GetValueOrDefault(f.Path, "") is var t && Memory.Secret().IsMatch(t) ? "" : t))];
    }

    static string Short(string folder)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\";
        return folder.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? folder[home.Length..] : folder;
    }

    static long _listed = -1;
    [GeneratedRegex(@"^(ok |claude |opus )*(apri(mi)?|mostra(mi)?|fammi vedere|open|show( me)?)( la cartella (del|di)| the folder of)? ?(il |lo |la |l'|the )?(file |numero |number )?(?<n>[1-5]|prim[oa]|second[oa]|terz[oa]|quart[oa]|quint[oa]|first|second|third|fourth|fifth|aprilo|quello)( one)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Picking();
    /// <summary>"Open the second one", said soon after a list.</summary>
    public static int? Pick(string request)
    {
        if (_last.Count == 0 || _listed < 0 || Environment.TickCount64 - _listed > 300_000 || Picking().Match(request.Trim().TrimEnd('.', '!', ' ')) is not { Success: true } m) return null;
        string n = m.Groups["n"].Value.ToLowerInvariant();
        int at = char.IsDigit(n[0]) ? n[0] - '0' : n[..2] switch { "pr" or "qu" when n.StartsWith("quell") || n.StartsWith("pr") => 1, "se" => 2, "te" or "th" => 3, "fo" => 4, "fi" => n == "first" ? 1 : 5, "qu" => n.StartsWith("quar") ? 4 : 5, _ => 1 };
        return at <= _last.Count ? at : null;
    }

    /// <summary>The folder window with that file marked. The file itself stays closed.</summary>
    public static string Reveal(int n)
    {
        if (n < 1 || n > _last.Count) throw new InvalidOperationException("no such number in the last list of files");
        string path = _last[n - 1].Path;
        if (!File.Exists(path) && !Directory.Exists(path)) throw new InvalidOperationException("the file is no longer there");
        System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose();
        return Path.GetFileName(path) + " is marked in the folder window";
    }
}
