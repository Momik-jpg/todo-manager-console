namespace TodoManagerConsole.Storage;

internal static class StorageSessionLock
{
    public static FileStream Acquire(string storagePath)
    {
        var lockPath = Path.GetFullPath(storagePath) + ".lock";
        Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);

        // A separate file is necessary because the JSON is atomically replaced.
        // Keep the empty file after closing to avoid races on deletion.
        return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
}
