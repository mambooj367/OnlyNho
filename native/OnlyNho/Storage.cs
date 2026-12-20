namespace OnlyNho;

sealed record Session(BoardState Board, GraphState Graph, int Tab, double Split, bool English, bool Reduced, string?[] Colors, bool Smooth = true);

sealed class Storage(string folder)
{
    public static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "OnlyNho", "Preview2");
    readonly string path = Path.Combine(folder, "workspace.json");
    readonly SemaphoreSlim writeLock = new(1, 1);
    long latest;
    public static async Task WriteAtomic(string destination, byte[] bytes)
    {
        string tmp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(tmp, bytes).ConfigureAwait(false);
            File.Move(tmp, destination, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public Session? Read()
    {
        if (!File.Exists(path) && folder == DirectoryPath)
        {
            var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MamboOJ", "UtilitiesNative", "Preview2", "workspace.json");
            if (File.Exists(legacy))
            {
                Directory.CreateDirectory(folder);
                File.Copy(legacy, path);
            }
        }
        if (!File.Exists(path))
            return null;
        return JsonSerializer.Deserialize<Session>(File.ReadAllBytes(path), Document.Json) ?? throw new InvalidDataException();
    }
    public void PreserveInvalid()
    {
        if (File.Exists(path))
            File.Copy(path, path + "." + DateTime.UtcNow.Ticks + ".bak");
    }
    public async Task Save(Session session)
    {
        var current = Interlocked.Increment(ref latest);
        await writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (current != Interlocked.Read(ref latest))
                return;
            byte[] bytes = await Task.Run(() => JsonSerializer.SerializeToUtf8Bytes(session, Document.Json)).ConfigureAwait(false);
            Directory.CreateDirectory(folder);
            await WriteAtomic(path, bytes).ConfigureAwait(false);
        }
        finally { writeLock.Release(); }
    }
}
