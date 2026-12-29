using System.Runtime.InteropServices;
using System.Text;

namespace Murmur.Store;

// Just enough to read a database, with the SQLite that comes with Windows.
public sealed unsafe class Sqlite : IDisposable
{
    private const string Library = "winsqlite3.dll";
    private const int Ok = 0,
        Row = 100,
        Done = 101,
        ReadOnly = 1;

    private nint db,
        query;

    public Sqlite(string file)
    {
        var result = sqlite3_open_v2(Text(file), out db, ReadOnly, 0);
        // Its own plugin may be writing.
        if (result == Ok)
            result = sqlite3_busy_timeout(db, 3000);
        Check(result);
    }

    public void Ask(string sql, params ReadOnlySpan<long> values)
    {
        sqlite3_finalize(query);
        query = 0;
        Check(sqlite3_prepare_v2(db, Text(sql), -1, out query, 0));
        for (var i = 0; i < values.Length; i++)
            Check(sqlite3_bind_int64(query, i + 1, values[i]));
    }

    public bool Next()
    {
        var result = sqlite3_step(query);
        if (result is not (Row or Done))
            Check(result);
        return result == Row;
    }

    public bool IsNull(int column) => sqlite3_column_type(query, column) == 5;

    public long Number(int column) => sqlite3_column_int64(query, column);

    // Only until the next row.
    public ReadOnlySpan<byte> Bytes(int column)
    {
        var at = sqlite3_column_blob(query, column);
        return new ReadOnlySpan<byte>((void*)at, at == 0 ? 0 : sqlite3_column_bytes(query, column));
    }

    private void Check(int result)
    {
        if (result == Ok)
            return;
        var why = Marshal.PtrToStringUTF8(sqlite3_errmsg(db));
        Dispose();
        throw new IOException($"SQLite: {why} ({result})");
    }

    private static byte[] Text(string s) => Encoding.UTF8.GetBytes(s + '\0');

    public void Dispose()
    {
        sqlite3_finalize(query);
        sqlite3_close_v2(db);
        (db, query) = (0, 0);
    }

    [DllImport(Library)]
    private static extern int sqlite3_open_v2(byte[] file, out nint db, int flags, nint vfs);

    [DllImport(Library)]
    private static extern int sqlite3_busy_timeout(nint db, int ms);

    [DllImport(Library)]
    private static extern int sqlite3_prepare_v2(nint db, byte[] sql, int length, out nint query, nint rest);

    [DllImport(Library)]
    private static extern int sqlite3_bind_int64(nint query, int at, long value);

    [DllImport(Library)]
    private static extern int sqlite3_step(nint query);

    [DllImport(Library)]
    private static extern int sqlite3_column_type(nint query, int column);

    [DllImport(Library)]
    private static extern long sqlite3_column_int64(nint query, int column);

    [DllImport(Library)]
    private static extern nint sqlite3_column_blob(nint query, int column);

    [DllImport(Library)]
    private static extern int sqlite3_column_bytes(nint query, int column);

    [DllImport(Library)]
    private static extern int sqlite3_finalize(nint query);

    [DllImport(Library)]
    private static extern int sqlite3_close_v2(nint db);

    [DllImport(Library)]
    private static extern nint sqlite3_errmsg(nint db);
}
