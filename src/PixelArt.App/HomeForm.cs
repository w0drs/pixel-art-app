using System.Diagnostics;
using System.Drawing.Drawing2D;
using PixelArt.Core;
using PixelArt.Generation;

namespace PixelArt.App;

public sealed class HomeForm : Form
{
    private readonly AppSettings settings;
    private readonly ProjectLibrary defaultLibrary;
    private ProjectLibrary library;
    private readonly ComboBox folderPicker = new() { Name = "ProjectFolders", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, DropDownWidth = 820 };
    private readonly List<string> folderPaths = new();
    private readonly Button disconnectFolder = new() { Text = "-", Name = "DisconnectProjectFolder", Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat };
    private readonly Label folderStatus = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.BottomLeft,
        ForeColor = Color.FromArgb(93, 111, 103), Font = new Font("Segoe UI", 9) };
    private Button createProjectButton = null!;
    private Button importProjectButton = null!;
    private Button openFolderButton = null!;
    private Button generationButton = null!;
    private readonly IReadOnlyList<ProjectGeneratorPlugin> generationPlugins;
    private readonly ContextMenuStrip generationMenu = new();
    private bool updatingFolders;
    private readonly FlowLayoutPanel projectsPanel = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(0, 4, 0, 0) };
    private readonly Label projectsTitle = new() { AutoSize = true, Font = new Font("Consolas", 16, FontStyle.Bold), ForeColor = Color.FromArgb(24, 65, 62) };
    private readonly List<Bitmap> thumbnails = new();
    private readonly ToolTip tips = new();

    public HomeForm(AppSettings settings, ProjectLibrary library, PixelDocument? startupDocument = null, string? sourcePath = null,
        IReadOnlyList<ProjectGeneratorPlugin>? generationPlugins = null)
    {
        this.settings = settings;
        this.generationPlugins = generationPlugins ??
            [new AnimeFacePlugin(Path.Combine(AppContext.BaseDirectory, "nn_files", "dit_model_b1.onnx"))];
        defaultLibrary = library;
        settings.NormalizeProjectFolders(defaultLibrary.RootPath);
        this.library = ProjectLibrary.SamePath(settings.SelectedProjectFolder!, defaultLibrary.RootPath)
            ? defaultLibrary : new ProjectLibrary(settings.SelectedProjectFolder!, true);
        Text = "PixelArt — Мои проекты";
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(247, 246, 239);
        ClientSize = new Size(1180, 780);
        MinimumSize = new Size(860, 620);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        BuildInterface();
        foreach (var plugin in this.generationPlugins)
        {
            var item = new ToolStripMenuItem(plugin.Name);
            item.Click += (_, _) => Run(() => GenerateProject(plugin));
            generationMenu.Items.Add(item);
        }
        RefreshFolderPicker();
        Shown += (_, _) =>
        {
            Run(RefreshProjects);
            if (startupDocument != null)
                BeginInvoke(() => Run(() => OpenStartupDocument(startupDocument, sourcePath)));
        };
    }

    private void BuildInterface()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(28), BackColor = BackColor };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 228));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        Controls.Add(layout);
        var hero = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.FromArgb(24, 65, 62) };
        hero.Paint += (_, e) =>
        {
            using var gradient = new LinearGradientBrush(hero.ClientRectangle, Color.FromArgb(24, 65, 62), Color.FromArgb(42, 105, 87), 20f);
            e.Graphics.FillRectangle(gradient, hero.ClientRectangle);
            using var square = new SolidBrush(Color.FromArgb(30, 246, 218, 117));
            for (int row = 0; row < 6; row++)
            for (int col = 0; col < 7; col++)
                if ((row + col) % 3 != 0 && hero.Width - 240 + col * 32 > 570)
                    e.Graphics.FillRectangle(square, hero.Width - 240 + col * 32, 20 + row * 32, 25, 25);
        };
        hero.Controls.Add(new Label { Text = "ВАША ПИКСЕЛЬНАЯ МАСТЕРСКАЯ", AutoSize = true, Location = new Point(24, 22),
            Font = new Font("Consolas", 10), ForeColor = Color.FromArgb(187, 216, 196), BackColor = Color.Transparent });
        hero.Controls.Add(new Label { Text = "PIXEL / ART", AutoSize = true, Location = new Point(20, 48),
            Font = new Font("Consolas", 36, FontStyle.Bold), ForeColor = Color.FromArgb(248, 240, 214), BackColor = Color.Transparent });
        hero.Controls.Add(new Label { Text = "Новый рисунок или знакомый мир. Все проекты — здесь.", AutoSize = true, Location = new Point(24, 116),
            ForeColor = Color.FromArgb(205, 226, 209), BackColor = Color.Transparent });
        createProjectButton = AddHeroButton(hero, "Создать проект", "CreateProject", 24, true, NewProject);
        importProjectButton = AddHeroButton(hero, "Импортировать", "ImportProject", 210, false, ImportProject);
        generationButton = AddHeroButton(hero, "Plugins", "GenerationPlugins", 396, false,
            () => generationMenu.Show(generationButton, new Point(0, generationButton.Height)));
        tips.SetToolTip(generationButton, "Создать проект с помощью плагина. anime_face: лицо 100×100, CPU, с возможностью остановки.");
        layout.Controls.Add(hero, 0, 0);

        var folders = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Margin = Padding.Empty };
        folders.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
        folders.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folders.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        folders.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        folders.Controls.Add(new Label { Text = "ПАПКА", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Consolas", 11) }, 0, 0);
        folderPicker.Margin = new Padding(0, 11, 4, 0);
        folderPicker.SelectedIndexChanged += (_, _) =>
        {
            if (!updatingFolders && folderPicker.SelectedIndex >= 0)
                Run(() => SelectProjectFolder(folderPaths[folderPicker.SelectedIndex]));
        };
        folders.Controls.Add(folderPicker, 1, 0);
        var connect = new Button { Text = "+", Name = "ConnectProjectFolder", Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, Margin = new Padding(4, 7, 0, 7) };
        connect.Click += (_, _) => Run(ChooseProjectFolder);
        tips.SetToolTip(connect, "Подключить папку с проектами, в том числе из Google Drive для компьютера. Файлы не копируются.");
        folders.Controls.Add(connect, 2, 0);
        disconnectFolder.Margin = new Padding(4, 7, 0, 7);
        disconnectFolder.Click += (_, _) => Run(DisconnectProjectFolder);
        tips.SetToolTip(disconnectFolder, "Убрать папку из списка. Сами проекты и папка не удаляются.");
        folders.Controls.Add(disconnectFolder, 3, 0);
        layout.Controls.Add(folders, 0, 1);

        var heading = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        projectsTitle.Location = new Point(0, 22);
        heading.Controls.Add(projectsTitle);
        var refresh = new Button { Text = "Обновить", Dock = DockStyle.Right, Width = 110, FlatStyle = FlatStyle.Flat, Margin = new Padding(0) };
        refresh.Click += (_, _) => Run(RefreshProjects);
        heading.Controls.Add(refresh);
        openFolderButton = new Button { Text = "Папка проектов", Dock = DockStyle.Right, Width = 150, FlatStyle = FlatStyle.Flat };
        openFolderButton.Click += (_, _) => Run(() =>
        {
            if (ProjectLibrary.SamePath(library.RootPath, defaultLibrary.RootPath)) Directory.CreateDirectory(library.RootPath);
            Process.Start(new ProcessStartInfo(library.RootPath) { UseShellExecute = true });
        });
        heading.Controls.Add(openFolderButton);
        layout.Controls.Add(heading, 0, 2);
        layout.Controls.Add(projectsPanel, 0, 3);
        layout.Controls.Add(folderStatus, 0, 4);
    }

    private Button AddHeroButton(Panel hero, string text, string name, int left, bool primary, Action action)
    {
        var button = new Button { Text = text, Name = name, Location = new Point(left, 163), Size = new Size(170, 42), FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Color.FromArgb(246, 218, 117) : Color.FromArgb(239, 243, 226), ForeColor = Color.FromArgb(24, 65, 62) };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => Run(action);
        hero.Controls.Add(button);
        return button;
    }

    private void ChooseProjectFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Подключить папку с проектами PixelArt", UseDescriptionForTitle = true, ShowNewFolderButton = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) ConnectProjectFolder(dialog.SelectedPath);
    }

    public void ConnectProjectFolder(string path)
    {
        path = ProjectLibrary.NormalizePath(path);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Папка недоступна: " + path);
        if (!ProjectLibrary.SamePath(path, defaultLibrary.RootPath) &&
            !settings.ProjectFolders.Any(existing => ProjectLibrary.SamePath(existing, path))) settings.ProjectFolders.Add(path);
        SelectProjectFolder(path);
    }

    public void SelectProjectFolder(string path)
    {
        path = ProjectLibrary.NormalizePath(path);
        bool local = ProjectLibrary.SamePath(path, defaultLibrary.RootPath);
        if (!local && !settings.ProjectFolders.Any(existing => ProjectLibrary.SamePath(existing, path)))
            throw new ArgumentException("Сначала подключите эту папку кнопкой +.");
        library = local ? defaultLibrary : new ProjectLibrary(path, true);
        settings.SelectedProjectFolder = path;
        RefreshFolderPicker();
        RefreshProjects();
    }

    public void DisconnectProjectFolder()
    {
        if (ProjectLibrary.SamePath(library.RootPath, defaultLibrary.RootPath)) return;
        settings.ProjectFolders.RemoveAll(path => ProjectLibrary.SamePath(path, library.RootPath));
        SelectProjectFolder(defaultLibrary.RootPath);
    }

    private void RefreshFolderPicker()
    {
        updatingFolders = true;
        try
        {
            folderPaths.Clear();
            folderPaths.Add(defaultLibrary.RootPath);
            folderPaths.AddRange(settings.ProjectFolders);
            folderPicker.Items.Clear();
            foreach (string path in folderPaths)
                folderPicker.Items.Add(ProjectLibrary.SamePath(path, defaultLibrary.RootPath) ? "На этом компьютере — " + path : path);
            folderPicker.SelectedIndex = folderPaths.FindIndex(path => ProjectLibrary.SamePath(path, library.RootPath));
            disconnectFolder.Enabled = !ProjectLibrary.SamePath(library.RootPath, defaultLibrary.RootPath);
        }
        finally { updatingFolders = false; }
    }

    private void OpenStartupDocument(PixelDocument document, string? sourcePath)
    {
        foreach (string root in new[] { library.RootPath }.Concat(folderPaths).Distinct().ToArray())
        {
            LibraryProject? existing;
            try
            {
                var candidate = ProjectLibrary.SamePath(root, defaultLibrary.RootPath) ? defaultLibrary : new ProjectLibrary(root, true);
                existing = candidate.FindByPath(sourcePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            if (existing == null) continue;
            SelectProjectFolder(root);
            OpenEditor(existing, document);
            return;
        }
        OpenEditor(library.Create(ImportName(sourcePath), document), document);
    }

    public void RefreshProjects()
    {
        List<LibraryProject> projects;
        try { projects = library.GetProjects(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ClearProjects();
            projectsTitle.Text = "ПАПКА НЕДОСТУПНА";
            SetFolderStatus(false, ex.Message);
            return;
        }
        SetFolderStatus(true, library.ScanWarnings.Count > 0 ? string.Join("\n", library.ScanWarnings) : null);
        projectsPanel.SuspendLayout();
        try
        {
            ClearProjects();
            projectsTitle.Text = $"МОИ ПРОЕКТЫ / {projects.Count}";
            if (projects.Count == 0)
            {
                projectsPanel.Controls.Add(new Label { Text = "ПОКА ЧИСТЫЙ ЛИСТ\n\nСоздайте первый холст или импортируйте изображение.\nПроект появится здесь, и к нему можно будет вернуться позже.",
                    AutoSize = true, Padding = new Padding(24, 44, 0, 0), ForeColor = Color.FromArgb(93, 111, 103) });
            }
            foreach (var project in projects) projectsPanel.Controls.Add(CreateCard(project));
        }
        finally { projectsPanel.ResumeLayout(); }
    }

    private void SetFolderStatus(bool available, string? warning)
    {
        createProjectButton.Enabled = importProjectButton.Enabled = openFolderButton.Enabled = generationButton.Enabled = available;
        folderStatus.ForeColor = warning == null ? Color.FromArgb(93, 111, 103) : Color.Firebrick;
        folderStatus.Text = !available ? "Папка недоступна: " + library.RootPath
            : library.RootPath + (warning == null ? "  /  Сохранение в эту папку. Ctrl+S — сохранить сейчас." : "  /  Часть файлов пропущена при поиске.");
        tips.SetToolTip(folderStatus, warning == null ? library.RootPath : library.RootPath + "\n" + warning);
    }

    private Control CreateCard(LibraryProject project)
    {
        var card = new Panel { Name = "ProjectCard:" + project.Id, Size = new Size(254, 270), BackColor = Color.White,
            Padding = new Padding(12), Margin = new Padding(0, 0, 18, 18), BorderStyle = BorderStyle.FixedSingle };
        var preview = new PictureBox { Location = new Point(12, 12), Size = new Size(228, 140), BackColor = Color.FromArgb(231, 235, 228), Cursor = Cursors.Hand };
        string details;
        try
        {
            var document = library.Load(project.Id);
            var image = CreateThumbnail(document);
            thumbnails.Add(image);
            preview.Image = image;
            details = $"{document.Width} × {document.Height} px  ·  {project.UpdatedUtc.ToLocalTime():dd.MM.yyyy HH:mm}";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
        {
            details = "Не удалось прочитать проект";
            tips.SetToolTip(preview, ex.Message);
        }
        preview.DoubleClick += (_, _) => Run(() => OpenEditor(project));
        tips.SetToolTip(card, project.FilePath);
        card.Controls.Add(preview);
        var title = new Label { Text = project.Name, AutoEllipsis = true, Location = new Point(12, 162), Size = new Size(228, 24), Font = new Font("Segoe UI", 11, FontStyle.Bold) };
        tips.SetToolTip(title, project.Name);
        card.Controls.Add(title);
        card.Controls.Add(new Label { Text = details, AutoEllipsis = true, Location = new Point(12, 190), Size = new Size(228, 22), ForeColor = Color.FromArgb(93, 111, 103), Font = new Font("Segoe UI", 8.5f) });
        AddCardButton(card, "Открыть", 12, 82, () => OpenEditor(project));
        AddCardButton(card, "Имя", 100, 58, () => RenameProject(project));
        AddCardButton(card, "Удалить", 164, 76, () => DeleteProject(project));
        return card;
    }

    private void AddCardButton(Panel card, string text, int left, int width, Action action)
    {
        var button = new Button { Text = text, Location = new Point(left, 224), Size = new Size(width, 30), FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9) };
        button.FlatAppearance.BorderColor = Color.FromArgb(213, 218, 204);
        button.Click += (_, _) => Run(action);
        card.Controls.Add(button);
    }

    private static Bitmap CreateThumbnail(PixelDocument document)
    {
        var thumbnail = new Bitmap(228, 140);
        using var graphics = Graphics.FromImage(thumbnail);
        graphics.Clear(Color.FromArgb(240, 242, 235));
        using var checker = new SolidBrush(Color.FromArgb(221, 226, 216));
        for (int y = 0; y < thumbnail.Height; y += 10)
        for (int x = 0; x < thumbnail.Width; x += 10)
            if ((x / 10 + y / 10) % 2 == 0) graphics.FillRectangle(checker, x, y, 10, 10);
        float scale = Math.Min(204f / document.Width, 120f / document.Height);
        if (scale >= 1) scale = MathF.Floor(scale);
        float width = document.Width * scale, height = document.Height * scale;
        using var image = ImageFiles.ToBitmap(document);
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.DrawImage(image, (thumbnail.Width - width) / 2, (thumbnail.Height - height) / 2, width, height);
        return thumbnail;
    }

    public void GenerateProject(ProjectGeneratorPlugin plugin)
    {
        var destination = library;
        if (!ProjectLibrary.SamePath(destination.RootPath, defaultLibrary.RootPath) && !Directory.Exists(destination.RootPath))
            throw new DirectoryNotFoundException("Выбранная папка проектов недоступна.");

        using var dialog = new GenerationDialog(plugin);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Document == null) return;
        // No project is created until the worker completes successfully without cancellation.
        var project = destination.Create(plugin.Name, dialog.Document);
        OpenEditor(project, dialog.Document, destination);
    }

    private void NewProject()
    {
        using var dialog = new ProjectDialog("Создать проект", "Новый проект", settings.NewWidth, settings.NewHeight);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var document = new PixelDocument(dialog.WidthPixels, dialog.HeightPixels);
        var project = library.Create(dialog.ProjectName, document);
        settings.NewWidth = dialog.WidthPixels;
        settings.NewHeight = dialog.HeightPixels;
        OpenEditor(project, document);
    }

    private void ImportProject()
    {
        using var dialog = new OpenFileDialog { Title = "Импортировать изображение или проект",
            Filter = "Изображения и проекты|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.pixelart;*.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var document = ImageFiles.Open(dialog.FileName);
        var project = library.Create(ImportName(dialog.FileName), document);
        OpenEditor(project, document);
    }

    private static string ImportName(string? path)
    {
        string name = path == null ? "Новый проект" : Path.GetFileNameWithoutExtension(path);
        name = new string(name.Where(c => !char.IsControl(c)).Take(80).ToArray()).Trim();
        return name.Length == 0 ? "Импортированный проект" : name;
    }

    private void OpenEditor(LibraryProject project, PixelDocument? document = null, ProjectLibrary? projectLibrary = null)
    {
        using var editor = new MainForm(projectLibrary ?? library, project, settings, document);
        Hide();
        try { editor.ShowDialog(); }
        finally
        {
            Show();
            Activate();
            RefreshProjects();
        }
    }

    private void RenameProject(LibraryProject project)
    {
        using var dialog = new ProjectDialog("Переименовать проект", project.Name, withSize: false);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        library.Rename(project.Id, dialog.ProjectName);
        RefreshProjects();
    }

    private void DeleteProject(LibraryProject project)
    {
        if (MessageBox.Show(this, $"Удалить «{project.Name}» из выбранной папки без возможности отмены?\nВ синхронизируемой папке удаление может передаться в облако. Другие файлы не удаляются.",
            "Удалить проект", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        library.Delete(project.Id);
        RefreshProjects();
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or
            System.Runtime.InteropServices.ExternalException or NotSupportedException or OutOfMemoryException)
        {
            MessageBox.Show(this, ex is OutOfMemoryException ? "Недостаточно памяти или изображение повреждено." : ex.Message,
                "Не удалось выполнить действие", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.N)) { Run(NewProject); return true; }
        if (keyData == (Keys.Control | Keys.O)) { Run(ImportProject); return true; }
        if (keyData == Keys.F5) { Run(RefreshProjects); return true; }
        if (keyData == Keys.F1)
        {
            MessageBox.Show(this, "Plugins → anime_face создает проект 100×100 с лицом нейросети на CPU. В окне генерации есть прогресс и кнопка остановки. При отмене проект не создается.\n\nКнопка + подключает папку без копирования файлов; список переключает папки, минус отключает без удаления.\nИщем .pixelart и совместимые .json, включая вложенные папки. F5 обновляет список.\nСоздание и импорт сохраняют новые проекты в выбранную папку. Редактирование найденного файла меняет оригинал.\nДля Google Drive используйте папку клиента синхронизации и сделайте проекты доступными офлайн.\nДвойной щелчок по превью открывает редактор. Изменения сохраняются автоматически.\nВ редакторе: Ctrl+S — сохранить сейчас, Ctrl+Shift+S — внешняя копия проекта.\nКнопка «Главная» и закрытие редактора возвращают к проектам.\n\nCtrl+N — создать, Ctrl+O — импортировать, F5 — обновить.\n\n" + CommandLine.HelpText, "Справка PixelArt");
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void ClearProjects()
    {
        foreach (Control control in projectsPanel.Controls.Cast<Control>().ToArray()) control.Dispose();
        projectsPanel.Controls.Clear();
        foreach (var image in thumbnails) image.Dispose();
        thumbnails.Clear();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel) return;
        try { settings.Save(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Не удалось сохранить настройки: " + ex.Message, "Настройки");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { ClearProjects(); tips.Dispose(); generationMenu.Dispose(); }
        base.Dispose(disposing);
    }
}
