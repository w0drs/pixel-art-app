namespace PixelArt.Core;

public sealed class LibraryProject
{
    public string Id { get; }
    public string Name { get; }
    public string FilePath { get; }
    public DateTime UpdatedUtc { get; }

    public LibraryProject(string id, string name, string filePath, DateTime updatedUtc)
    {
        Id = id;
        Name = name;
        FilePath = filePath;
        UpdatedUtc = updatedUtc;
    }
}

public sealed class ProjectLibrary
{
    private readonly JsonDocumentStore store = new();
    private readonly bool requireExistingRoot;
    private readonly List<string> scanWarnings = new();
    private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    public string RootPath { get; }
    public IReadOnlyList<string> ScanWarnings => scanWarnings;

    public ProjectLibrary(string rootPath, bool requireExistingRoot = false)
    {
        RootPath = NormalizePath(rootPath);
        this.requireExistingRoot = requireExistingRoot;
    }

    public static string NormalizePath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    public static bool SamePath(string first, string second) => string.Equals(NormalizePath(first), NormalizePath(second), PathComparison);

    public List<LibraryProject> GetProjects()
    {
        scanWarnings.Clear();
        EnsureRootAvailable();
        if (!Directory.Exists(RootPath)) return new List<LibraryProject>();
        var projects = new List<LibraryProject>();
        var pending = new Stack<string>();
        pending.Push(RootPath);
        while (pending.Count > 0)
        {
            string folder = pending.Pop();
            try
            {
                foreach (string file in Directory.EnumerateFiles(folder))
                {
                    string extension = Path.GetExtension(file);
                    bool json = extension.Equals(".json", StringComparison.OrdinalIgnoreCase);
                    if (!json && !extension.Equals(".pixelart", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        if (new FileInfo(file).LinkTarget != null) continue;
                        // Не принимаем settings.json и другие посторонние JSON за проекты.
                        if (json)
                        {
                            try { store.Load(file); }
                            catch (InvalidDataException) { continue; }
                        }
                        projects.Add(Describe(file));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        scanWarnings.Add($"{Path.GetRelativePath(RootPath, file)}: {ex.Message}");
                    }
                }
                foreach (string child in Directory.EnumerateDirectories(folder))
                {
                    try
                    {
                        var attributes = File.GetAttributes(child);
                        // Облачные placeholders тоже бывают ReparsePoint, поэтому проверяем именно ссылки.
                        if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 &&
                            new DirectoryInfo(child).LinkTarget == null) pending.Push(child);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        scanWarnings.Add($"{Path.GetRelativePath(RootPath, child)}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (SamePath(folder, RootPath)) throw;
                scanWarnings.Add($"{Path.GetRelativePath(RootPath, folder)}: {ex.Message}");
            }
        }
        return projects.OrderByDescending(project => project.UpdatedUtc).ThenBy(project => project.Id).ToList();
    }

    private LibraryProject Describe(string file)
    {
        string parent = Path.GetDirectoryName(file)!;
        string? managed = GetManagedFolder(file);
        string id = managed != null && Path.GetFileName(file) == "document.pixelart" &&
            SamePath(Path.GetDirectoryName(parent)!, RootPath)
            ? Path.GetFileName(parent)
            : "file:" + Path.GetRelativePath(RootPath, file).Replace(Path.DirectorySeparatorChar, '/');
        string name = Path.GetFileNameWithoutExtension(file);
        if (managed != null)
        {
            name = "Без имени";
            try
            {
                string namePath = Path.Combine(managed, "name.txt");
                if (File.Exists(namePath) && new FileInfo(namePath).Length <= 4096)
                    name = ValidateName(File.ReadAllText(namePath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return new LibraryProject(id, name, file, File.GetLastWriteTimeUtc(file));
    }

    public LibraryProject Create(string name, PixelDocument document)
    {
        name = ValidateName(name);
        EnsureRootAvailable();
        string folder = Path.Combine(RootPath, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            WriteName(folder, name);
            store.Save(document, Path.Combine(folder, "document.pixelart"));
        }
        catch
        {
            try { Directory.Delete(folder, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
        return Describe(Path.Combine(folder, "document.pixelart"));
    }

    public PixelDocument Load(string id) => store.Load(GetExistingFile(id));
    public void Save(string id, PixelDocument document) => store.Save(document, GetExistingFile(id));

    public void Rename(string id, string name)
    {
        name = ValidateName(name);
        string file = GetExistingFile(id);
        string? managed = GetManagedFolder(file);
        if (managed != null) { WriteName(managed, name); return; }
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "." or ".." || name.EndsWith('.'))
            throw new ArgumentException("Название отдельного проекта должно быть допустимым именем файла.");
        string target = Path.Combine(Path.GetDirectoryName(file)!, name + Path.GetExtension(file));
        if (string.Equals(file, target, StringComparison.Ordinal)) return;
        File.Move(file, target); // Не перезаписываем другой проект с таким именем.
    }

    public void Delete(string id)
    {
        string file = GetExistingFile(id);
        string? managed = GetManagedFolder(file);
        File.Delete(file);
        if (managed == null) return;
        File.Delete(Path.Combine(managed, "name.txt"));
        // В подключенной папке рядом могут лежать чужие файлы: их никогда не удаляем.
        if (!SamePath(managed, RootPath) && !Directory.EnumerateFileSystemEntries(managed).Any())
            Directory.Delete(managed);
    }

    public LibraryProject? FindByPath(string? path)
    {
        if (path == null) return null;
        string fullPath = Path.GetFullPath(path);
        string prefix = Path.EndsInDirectorySeparator(RootPath) ? RootPath : RootPath + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(prefix, PathComparison) || !File.Exists(fullPath) ||
            Path.GetExtension(fullPath).ToLowerInvariant() is not (".pixelart" or ".json")) return null;
        string id = "file:" + Path.GetRelativePath(RootPath, fullPath);
        string file = GetExistingFile(id);
        if (Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            try { store.Load(file); }
            catch (InvalidDataException) { return null; }
        }
        return Describe(file);
    }

    private void EnsureRootAvailable()
    {
        if (requireExistingRoot && !Directory.Exists(RootPath))
            throw new DirectoryNotFoundException("Подключенная папка недоступна. Проверьте диск и клиент синхронизации: " + RootPath);
    }

    private static string? GetManagedFolder(string file)
    {
        string parent = Path.GetDirectoryName(file)!;
        return Path.GetFileName(file).Equals("document.pixelart", StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParseExact(Path.GetFileName(parent), "N", out _) ? parent : null;
    }

    private string GetExistingFile(string id)
    {
        EnsureRootAvailable();
        string file;
        if (Guid.TryParseExact(id, "N", out _)) file = Path.Combine(RootPath, id, "document.pixelart");
        else if (id.StartsWith("file:", StringComparison.Ordinal))
        {
            string relative = id[5..];
            if (Path.IsPathRooted(relative)) throw new ArgumentException("Путь проекта должен быть относительным.");
            file = Path.GetFullPath(Path.Combine(RootPath, relative));
        }
        else throw new ArgumentException("Неверный ID проекта.");
        string prefix = Path.EndsInDirectorySeparator(RootPath) ? RootPath : RootPath + Path.DirectorySeparatorChar;
        if (!file.StartsWith(prefix, PathComparison) ||
            Path.GetExtension(file).ToLowerInvariant() is not (".pixelart" or ".json"))
            throw new ArgumentException("Проект должен находиться внутри выбранной папки.");
        if (!File.Exists(file)) throw new FileNotFoundException("Проект отсутствует в выбранной папке.", file);
        if (new FileInfo(file).LinkTarget != null)
            throw new IOException("Ссылки на файлы не поддерживаются.");
        var directory = new DirectoryInfo(Path.GetDirectoryName(file)!);
        while (!SamePath(directory.FullName, RootPath))
        {
            if (directory.LinkTarget != null)
                throw new IOException("Проект находится в папке-ссылке.");
            directory = directory.Parent ?? throw new IOException("Проект вне выбранной папки.");
        }
        return file;
    }

    public static string ValidateName(string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 80 || name.Any(char.IsControl))
            throw new ArgumentException("Название должно содержать от 1 до 80 символов без переносов строк.");
        return name;
    }

    private static void WriteName(string folder, string name)
    {
        string target = Path.Combine(folder, "name.txt");
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, name);
            File.Move(temporary, target, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
