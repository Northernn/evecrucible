namespace EveCrucible.Server;

public sealed class ServerConfiguration
{
    public string DbUsername { get; init; } = "evecrucible";
    public string DbPassword { get; init; } = "";
    public string DbHostname { get; init; } = "localhost";
    public int DbPort { get; init; } = 3306;
    public string DbName { get; init; } = "evecrucible";

    public string MachoMode { get; init; } = "single";

    public string LogDirectory { get; init; } = "logs";
    public string LogFile { get; init; } = "Node.log";

    public bool AutoAccount { get; init; }
    public long DefaultRole { get; init; } = 0x1 | 0x2 | 0x4; // PLAYER | NEWBIE | LOGIN
    public string LoginMessageType { get; init; } = "MESSAGE";
    public string LoginMessage { get; init; } = "";

    public string BuildMySqlConnectionString() =>
        $"Server={DbHostname};Port={DbPort};Database={DbName};User ID={DbUsername};Password={DbPassword};";

    public static ServerConfiguration Load(string? explicitPath = null)
    {
        string path = ResolveConfigPath(explicitPath);
        if (!File.Exists(path))
            throw new FileNotFoundException($"Configuration file not found: {path}", path);

        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        string currentSection = "";

        foreach (string rawLine in File.ReadAllLines(path))
        {
            string line = StripComment(rawLine).Trim();
            if (line.Length == 0)
                continue;

            if (line.StartsWith('[') && line.EndsWith(']') && line.Length > 2)
            {
                currentSection = line[1..^1].Trim();
                if (!sections.ContainsKey(currentSection))
                    sections[currentSection] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                continue;
            }

            int eq = line.IndexOf('=');
            if (eq <= 0)
                continue;

            string key = line[..eq].Trim();
            string val = line[(eq + 1)..].Trim();

            if (!sections.TryGetValue(currentSection, out var dict))
            {
                dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                sections[currentSection] = dict;
            }

            dict[key] = val;
        }

        string Get(string sec, string key, string fallback = "") =>
            sections.TryGetValue(sec, out var d) && d.TryGetValue(key, out var v) ? v : fallback;

        string hostRaw = Get("database", "hostname", "localhost");
        int port = 3306;
        string host = hostRaw;
        int colon = hostRaw.LastIndexOf(':');
        if (colon > 0 && int.TryParse(hostRaw[(colon + 1)..], out int parsedPort))
        {
            host = hostRaw[..colon];
            port = parsedPort;
        }

	string autoRaw = Get("authentication", "autoaccount", "no").Trim();
	bool autoAccount = autoRaw.Equals("yes", StringComparison.OrdinalIgnoreCase)
	    || autoRaw.Equals("true", StringComparison.OrdinalIgnoreCase)
	    || autoRaw == "1";

        long roleMask = ParseRoles(Get("authentication", "role", "ROLE_PLAYER, ROLE_LOGIN"));

        return new ServerConfiguration
        {
            DbUsername = Get("database", "username", "evecrucible"),
            DbPassword = Get("database", "password", ""),
            DbHostname = host,
            DbPort = port,
            DbName = Get("database", "name", "evecrucible"),
            MachoMode = Get("machonet", "mode", "single"),
            LogDirectory = Get("logfile", "directory", "logs"),
            LogFile = Get("logfile", "logfile", "Node.log"),
            AutoAccount = autoAccount,
            DefaultRole = roleMask,
            LoginMessageType = Get("authentication", "loginMessageType", "MESSAGE"),
            LoginMessage = Get("authentication", "loginMessage", ""),
        };
    }

    private static string ResolveConfigPath(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
            return explicitPath;

        // 1. Current working directory (e.g. /home/EvE/evecrucible/configuration.conf)
        string cwdPath = Path.Combine(Directory.GetCurrentDirectory(), "configuration.conf");
        if (File.Exists(cwdPath))
            return cwdPath;

        // 2. Output / server binary directory
        return Path.Combine(AppContext.BaseDirectory, "configuration.conf");
    }

    private static string StripComment(string line)
    {
        string trimmedStart = line.TrimStart();
        if (trimmedStart.StartsWith('#') || trimmedStart.StartsWith(';'))
            return string.Empty;

        for (int i = 1; i < line.Length; i++)
        {
            if ((line[i] == '#' || line[i] == ';') && char.IsWhiteSpace(line[i - 1]))
                return line[..i];
        }
        return line;
    }

    private static long ParseRoles(string rolesCsv)
    {
        // Adjust bit values to match your EveCrucible role constants if needed.
        long mask = 0;
        foreach (string part in rolesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            mask |= part.ToUpperInvariant() switch
            {
                "ROLE_PLAYER" => 1L << 0,
                "ROLE_LOGIN" => 1L << 1,
                "ROLE_ADMIN" => 1L << 2,
                "ROLE_QA" => 1L << 3,
                "ROLE_SPAWN" => 1L << 4,
                "ROLE_GML" => 1L << 5,
                "ROLE_GDL" => 1L << 6,
                "ROLE_GDH" => 1L << 7,
                "ROLE_HOSTING" => 1L << 8,
                "ROLE_PROGRAMMER" => 1L << 9,
                _ => 0L,
            };
        }
        return mask == 0 ? (1L << 0) | (1L << 1) : mask;
    }
}
