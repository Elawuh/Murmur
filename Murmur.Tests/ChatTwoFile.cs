using System.Runtime.InteropServices;
using System.Text;

// A database like the one Chat 2 keeps.
internal static class ChatTwoFile
{
    public static void Make(
        string file,
        IEnumerable<(long Receiver, DateTime Time, int Type, byte[] Sender, byte[] Content, bool Deleted)> messages
    )
    {
        sqlite3_open_v2(Encoding.UTF8.GetBytes(file + '\0'), out var db, 6, 0);
        void Do(string sql)
        {
            if (sqlite3_exec(db, Encoding.UTF8.GetBytes(sql + '\0'), 0, 0, 0) is not 0 and var result)
                throw new InvalidOperationException($"{result}: {sql}");
        }

        Do(
            """
            PRAGMA journal_mode = WAL;
            CREATE TABLE messages (Id BLOB PRIMARY KEY NOT NULL, Receiver INTEGER NOT NULL, ContentId INTEGER NOT NULL,
            Date INTEGER NOT NULL, Sender BLOB NOT NULL, Content BLOB NOT NULL, SenderSource BLOB NOT NULL, ContentSource BLOB NOT NULL,
            ExtraChatChannel BLOB NOT NULL, Deleted BOOLEAN NOT NULL DEFAULT false, ChatType INTEGER, SourceKind INTEGER, TargetKind INTEGER)
            """
        );
        foreach (var m in messages)
            Do(
                $"INSERT INTO messages VALUES (randomblob(16), {m.Receiver}, 0, {new DateTimeOffset(m.Time).ToUnixTimeMilliseconds()}, x'', x'', "
                    + $"x'{Convert.ToHexString(m.Sender)}', x'{Convert.ToHexString(m.Content)}', '{Guid.Empty}', {(m.Deleted ? 1 : 0)}, {m.Type}, 0, 0)"
            );
        sqlite3_close_v2(db);
    }

    [DllImport("winsqlite3.dll")]
    private static extern int sqlite3_open_v2(byte[] file, out nint db, int flags, nint vfs);

    [DllImport("winsqlite3.dll")]
    private static extern int sqlite3_exec(nint db, byte[] sql, nint callback, nint with, nint error);

    [DllImport("winsqlite3.dll")]
    private static extern int sqlite3_close_v2(nint db);
}
