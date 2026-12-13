using PixelArt.Core;

namespace PixelArt.App;

public sealed class ProjectDialog : Form
{
    private readonly TextBox nameInput;
    private readonly NumericUpDown widthInput;
    private readonly NumericUpDown heightInput;
    public string ProjectName => nameInput.Text.Trim();
    public int WidthPixels => (int)widthInput.Value;
    public int HeightPixels => (int)heightInput.Value;

    public ProjectDialog(string title, string name, int width = 32, int height = 32, bool withSize = true)
    {
        Text = title;
        Font = new Font("Segoe UI", 10);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(24) };
        Controls.Add(layout);
        nameInput = new TextBox { Name = "ProjectName", Text = name, Width = 250, MaxLength = 80 };
        widthInput = new NumericUpDown { Minimum = 1, Maximum = 256, Value = Math.Clamp(width, 1, 256), Width = 110 };
        heightInput = new NumericUpDown { Minimum = 1, Maximum = 256, Value = Math.Clamp(height, 1, 256), Width = 110 };
        AddRow(layout, "Название", nameInput);
        if (withSize)
        {
            AddRow(layout, "Ширина, px", widthInput);
            AddRow(layout, "Высота, px", heightInput);
        }
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 14, 0, 0) };
        var ok = new Button { Text = "Готово", AutoSize = true };
        var cancel = new Button { Text = "Отмена", AutoSize = true, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) =>
        {
            try { ProjectLibrary.ValidateName(ProjectName); DialogResult = DialogResult.OK; }
            catch (ArgumentException ex) { MessageBox.Show(this, ex.Message, "Название проекта"); nameInput.Focus(); }
        };
        buttons.Controls.AddRange([ok, cancel]);
        layout.Controls.Add(buttons, 0, layout.RowCount++);
        layout.SetColumnSpan(buttons, 2);
        AcceptButton = ok;
        CancelButton = cancel;
        Shown += (_, _) => { nameInput.Focus(); nameInput.SelectAll(); };
    }

    private static void AddRow(TableLayoutPanel layout, string label, Control input)
    {
        int row = layout.RowCount++;
        layout.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 5, 16, 15) }, 0, row);
        layout.Controls.Add(input, 1, row);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            widthInput.Dispose();
            heightInput.Dispose();
        }
        base.Dispose(disposing);
    }
}
