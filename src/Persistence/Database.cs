using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

using Selur.McpGateway.Models.Audit;

namespace Selur.McpGateway.Persistence;

/// <summary>
/// Creates and opens the persistent gateway database.
/// </summary>
public sealed class Database : IDatabase
{
    /// <summary>
    /// Initializes a SQLite file and enforces referential integrity.
    /// </summary>
    /// <param name="options">
    /// The validated file location.
    /// </param>
    /// <param name="notifications">
    /// The validated receiver configuration used during recovery.
    /// </param>
    public Database(
        IOptions<StorageOptions> options,
        IOptions<NotificationOptions> notifications)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(notifications);
        var destination = notifications.Value.Destination;
        var path = Path.GetFullPath(options.Value.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true
        }.ToString();
        using var connection = Open();
        using var command = connection.CreateCommand();
        using (var transaction = connection.BeginTransaction())
        {
            Upgrade(new SqliteSession(transaction), destination);
        }
        command.CommandText = "PRAGMA journal_mode = WAL";
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Applies schema upgrades and recovers interrupted work atomically.
    /// </summary>
    /// <param name="tx">
    /// The startup transaction.
    /// </param>
    /// <param name="destination">
    /// The configured notification destination identifier, if enabled.
    /// </param>
    internal static void Upgrade(IStorageTransaction tx, string? destination)
    {
        ArgumentNullException.ThrowIfNull(tx);
        var version = tx.Query("PRAGMA user_version", r => r.GetInt32(0)).Single();
        if (version > _upgrades.Length || version < 0)
        {
            throw new InvalidOperationException(
                "Unsupported Selur database version. Use a compatible release.");
        }

        while (version < _upgrades.Length)
        {
            tx.Execute(_upgrades[version]);
            version++;
            tx.Execute($"PRAGMA user_version = {version}");
        }
        tx.Execute("DELETE FROM notification_target");
        if (destination != null)
        {
            tx.Execute("INSERT INTO notification_target VALUES ($p0,$p1)",
                destination,
                (long)OperatorAlerts.Reminder.TotalMilliseconds);
        }
        tx.Execute(
            "UPDATE calls SET outcome='Outcome unknown' WHERE outcome='Pending'");
        tx.Commit();
    }

    /// <inheritdoc/>
    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    /// <inheritdoc/>
    public Lock Writer { get; } = new();

    private readonly string _connectionString;
    private const string SCHEMA = """
        CREATE TABLE IF NOT EXISTS agents (id TEXT
        PRIMARY KEY, digest TEXT NOT NULL UNIQUE);
        CREATE TABLE IF NOT EXISTS assignments (
            agent TEXT REFERENCES agents(id) ON DELETE CASCADE, role TEXT, project TEXT,
            PRIMARY KEY (agent, role, project));
        CREATE TABLE IF NOT EXISTS services (id TEXT PRIMARY KEY, endpoint TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS secrets (
            source TEXT PRIMARY KEY REFERENCES services(id), protected_key TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS tools (
            source TEXT REFERENCES services(id), name TEXT, description TEXT, schema TEXT,
            parameters TEXT, required TEXT, PRIMARY KEY (source, name));
        CREATE TABLE IF NOT EXISTS grants (
            role TEXT, source TEXT, tool TEXT, rules TEXT,
            PRIMARY KEY (role, source, tool),
            FOREIGN KEY (source, tool) REFERENCES tools(source, name) ON DELETE CASCADE);
        CREATE TABLE IF NOT EXISTS calls (
            id INTEGER PRIMARY KEY, started TEXT, agent TEXT, source TEXT, tool TEXT,
            allowed INTEGER, outcome TEXT, duration INTEGER);
        """;

    private static readonly string[] _upgrades = [SCHEMA,
        """
        ALTER TABLE agents ADD COLUMN suspended INTEGER NOT NULL DEFAULT 0;
        """,
        """
        CREATE TABLE operators(id TEXT
        PRIMARY KEY, digest TEXT NOT NULL UNIQUE, permission TEXT NOT NULL);
        CREATE TABLE changes(id INTEGER PRIMARY KEY AUTOINCREMENT,
        at TEXT NOT NULL, actor TEXT NOT NULL,
            action TEXT NOT NULL, target TEXT NOT NULL);
        ALTER TABLE calls ADD COLUMN correlation TEXT;
        CREATE UNIQUE INDEX call_correlation ON calls(correlation);
        """,
        """
        ALTER TABLE assignments ADD COLUMN expires INTEGER;
        ALTER TABLE grants ADD COLUMN expires INTEGER;
        """,
        """
        ALTER TABLE tools ADD COLUMN review INTEGER NOT NULL DEFAULT 0;
        CREATE TABLE approvals(id TEXT
        PRIMARY KEY, fingerprint TEXT NOT NULL, agent TEXT NOT NULL,
            tool TEXT NOT NULL, project TEXT NOT NULL,
            fields TEXT NOT NULL, revision INTEGER NOT NULL,
            expires INTEGER NOT NULL, status TEXT NOT NULL, reviewer TEXT,
            reason TEXT, decided INTEGER, dispatch TEXT);
        CREATE INDEX matching_approval ON approvals(fingerprint,status,expires);
        """,
        """
        ALTER TABLE agents ADD COLUMN budget INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE services ADD COLUMN capacity INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE tools ADD COLUMN projection TEXT NOT NULL DEFAULT '[]';
        CREATE INDEX call_budget ON calls(agent,allowed,started);
        CREATE INDEX call_capacity ON calls(source,outcome);
        """,
        """
        ALTER TABLE services ADD COLUMN disabled INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE services ADD COLUMN discovered INTEGER;
        """,
        """
        ALTER TABLE services ADD COLUMN binding TEXT;
        """,
        """
        ALTER TABLE calls ADD COLUMN review_id TEXT;
        CREATE INDEX review_dispatch ON approvals(dispatch);
        CREATE INDEX calls_by_review ON calls(review_id);
        """,
        """
        UPDATE calls SET correlation='legacy-'||id WHERE correlation IS NULL;
        ALTER TABLE calls ADD COLUMN resolved INTEGER NOT NULL DEFAULT 0;
        CREATE TABLE findings(id INTEGER PRIMARY KEY, correlation TEXT NOT NULL
        REFERENCES calls(correlation)
            ON DELETE CASCADE, at TEXT NOT NULL, actor TEXT NOT NULL,
            result TEXT NOT NULL, evidence TEXT NOT NULL);
        CREATE INDEX finding_history ON findings(correlation,id);
        CREATE VIEW unresolved AS SELECT * FROM calls WHERE allowed=1 AND resolved=0
            AND outcome IN ('Failed','Cancelled','Response withheld','Outcome unknown');
        """,
        """
        ALTER TABLE services ADD COLUMN binding_id TEXT;
        ALTER TABLE calls ADD COLUMN binding_id TEXT;
        ALTER TABLE calls ADD COLUMN lookup_until INTEGER;
        """,
        """
        CREATE TABLE notification_target(destination TEXT
        PRIMARY KEY, reminder INTEGER NOT NULL);
        CREATE TABLE notifications(
            id TEXT PRIMARY KEY DEFAULT (lower(hex(randomblob(16)))),
            destination TEXT NOT NULL, kind TEXT NOT NULL, reference TEXT NOT NULL,
            due INTEGER NOT NULL, attempts INTEGER NOT NULL DEFAULT 0,
            UNIQUE(destination,kind,reference));
        CREATE INDEX delivery_schedule ON notifications(destination,due);
        CREATE INDEX delivery_reference ON notifications(reference);
        CREATE TRIGGER review_notifications AFTER INSERT
        ON approvals WHEN NEW.status='Waiting'
        BEGIN
            INSERT INTO notifications(destination,kind,reference,due)
                SELECT destination,'review.pending',NEW.id,0 FROM notification_target;
            INSERT INTO notifications(destination,kind,reference,due)
                SELECT destination,'review.expiring',NEW.id,NEW.expires-reminder
                FROM notification_target;
        END;
        CREATE TRIGGER call_notification AFTER UPDATE OF outcome ON calls
        WHEN EXISTS(SELECT 1 FROM unresolved WHERE correlation=NEW.correlation)
        BEGIN
            INSERT INTO notifications(destination,kind,reference,due)
                SELECT destination,'call.unresolved',NEW.correlation,0
                FROM notification_target;
        END;
        CREATE TRIGGER close_review AFTER UPDATE OF status
        ON approvals WHEN NEW.status<>'Waiting'
        BEGIN DELETE FROM notifications WHERE reference=NEW.id; END;
        CREATE TRIGGER close_investigation AFTER UPDATE OF resolved
        ON calls WHEN NEW.resolved=1
        BEGIN DELETE FROM notifications WHERE reference=NEW.correlation; END;
        CREATE TRIGGER forget_review AFTER DELETE ON approvals
        BEGIN DELETE FROM notifications WHERE reference=OLD.id; END;
        CREATE TRIGGER forget_dispatch AFTER DELETE ON calls
        BEGIN DELETE FROM notifications WHERE reference=OLD.correlation
        AND kind='call.unresolved'; END;
        """,
        """
        ALTER TABLE assignments ADD COLUMN version TEXT;
        ALTER TABLE grants ADD COLUMN version TEXT;
        UPDATE assignments SET version=lower(hex(randomblob(16)));
        UPDATE grants SET version=lower(hex(randomblob(16)));
        ALTER TABLE calls ADD COLUMN policy_revision INTEGER;
        ALTER TABLE calls ADD COLUMN policy_reason TEXT;
        ALTER TABLE calls ADD COLUMN policy_role TEXT;
        ALTER TABLE calls ADD COLUMN assignment_version TEXT;
        ALTER TABLE calls ADD COLUMN grant_version TEXT;
        ALTER TABLE calls ADD COLUMN reservation TEXT;
        CREATE TABLE attribution_coverage(since INTEGER NOT NULL);
        INSERT INTO attribution_coverage
        VALUES(CAST(unixepoch('now','subsec')*1000 AS INTEGER));
        """,
        """
        CREATE TABLE policy_suites(name TEXT, version INTEGER,
        required INTEGER NOT NULL, examples TEXT NOT NULL,
            actor TEXT NOT NULL, saved INTEGER NOT NULL, PRIMARY KEY(name,version));
        CREATE VIEW current_suites AS SELECT * FROM policy_suites s
            WHERE version=(SELECT max(version) FROM policy_suites WHERE name=s.name);
        """,
        """
        CREATE TABLE catalog_checks(source TEXT PRIMARY KEY
        REFERENCES services(id) ON DELETE CASCADE,
            minutes INTEGER NOT NULL, due INTEGER NOT NULL, ticket TEXT,
            attempted INTEGER, succeeded INTEGER,
            failed INTEGER NOT NULL DEFAULT 0, differences TEXT,
            observed INTEGER, actor TEXT NOT NULL);
        CREATE INDEX catalog_due ON catalog_checks(due);
        """,
        """
        ALTER TABLE agents ADD COLUMN credential TEXT;
        ALTER TABLE agents ADD COLUMN last_used INTEGER;
        ALTER TABLE agents ADD COLUMN previous_id TEXT;
        ALTER TABLE agents ADD COLUMN previous_digest TEXT;
        ALTER TABLE agents ADD COLUMN previous_used INTEGER;
        ALTER TABLE agents ADD COLUMN retire_at INTEGER;
        UPDATE agents SET credential=lower(hex(randomblob(16)));
        CREATE UNIQUE INDEX previous_credential ON agents(previous_digest);
        """,
        """
        CREATE INDEX permitted_history
        ON calls(started,assignment_version,grant_version) WHERE allowed=1;
        """,
        """
        ALTER TABLE changes ADD COLUMN review_evidence TEXT;
        """,
        """
        ALTER TABLE agents ADD COLUMN registration TEXT;
        UPDATE agents SET registration=lower(hex(randomblob(16)));
        CREATE TRIGGER agent_identity AFTER INSERT ON agents BEGIN
         UPDATE agents SET registration=lower(hex(randomblob(16))) WHERE id=NEW.id;
        END;
        ALTER TABLE tools ADD COLUMN registration TEXT;
        ALTER TABLE tools ADD COLUMN controls TEXT;
        UPDATE tools SET registration=lower(hex(randomblob(16))),
        controls=lower(hex(randomblob(16)));
        CREATE TRIGGER tool_identity AFTER INSERT ON tools BEGIN
         UPDATE tools SET registration=lower(hex(randomblob(16))),
         controls=lower(hex(randomblob(16)))
         WHERE source=NEW.source AND name=NEW.name;
        END;
        CREATE TRIGGER control_identity AFTER UPDATE OF review,projection ON tools
        WHEN OLD.review<>NEW.review OR OLD.projection<>NEW.projection BEGIN
         UPDATE tools SET controls=lower(hex(randomblob(16)))
         WHERE source=NEW.source AND name=NEW.name;
        END;
        CREATE TABLE target_revisions(target TEXT PRIMARY KEY,revision INTEGER NOT NULL);
        CREATE TABLE policy_history(revision INTEGER
        REFERENCES changes(id) ON DELETE CASCADE,
         target TEXT,agent TEXT,role TEXT,tool TEXT,version TEXT,delta TEXT NOT NULL,
         PRIMARY KEY(revision,target));
        CREATE INDEX policy_version ON policy_history(version);
        """,
        """
        ALTER TABLE operators ADD COLUMN registration TEXT;
        UPDATE operators SET registration=lower(hex(randomblob(16)));
        CREATE UNIQUE INDEX operator_registration ON operators(registration);
        CREATE TABLE proposals(id TEXT PRIMARY KEY,owner TEXT NOT NULL
        REFERENCES operators(registration) ON DELETE CASCADE,
         author TEXT NOT NULL,title TEXT NOT NULL,version INTEGER NOT NULL,
         updated INTEGER NOT NULL,plan TEXT NOT NULL);
        CREATE INDEX private_proposals ON proposals(owner,updated);
        """,
        """
        ALTER TABLE proposals ADD COLUMN status TEXT NOT NULL DEFAULT 'Private';
        ALTER TABLE proposals ADD COLUMN submission TEXT;
        CREATE TABLE proposal_activity(id INTEGER
        PRIMARY KEY, proposal TEXT NOT NULL,version INTEGER NOT NULL,
            author TEXT NOT NULL, actor TEXT NOT NULL, action TEXT NOT NULL,
            at INTEGER NOT NULL,revision INTEGER);
        CREATE INDEX request_status ON proposals(status,updated);
        """,
        """
        ALTER TABLE grants ADD COLUMN origin TEXT;
        """,
        """
        CREATE TABLE role_baselines(name TEXT NOT NULL,version INTEGER NOT NULL,
        role TEXT NOT NULL,author TEXT NOT NULL,
            revision INTEGER NOT NULL,detail TEXT NOT NULL,PRIMARY KEY(name,version));
        """,
        """
        CREATE TABLE baseline_exceptions(name TEXT NOT NULL,
        version INTEGER NOT NULL,target TEXT NOT NULL,
            detail TEXT NOT NULL,PRIMARY KEY(name,version,target),
            FOREIGN KEY(name, version) REFERENCES role_baselines(name,version));
        """
    ];
}
