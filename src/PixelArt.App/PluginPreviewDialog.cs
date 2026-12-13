using PixelArt.Core;

namespace PixelArt.App;

public sealed class PluginPreviewDialog : Form
{
    public PluginPreviewDialog(string pluginName, PixelDocument result)
    {
        Text = pluginName + " - предпросмотр";
        Name = "PluginPreview";
        ClientSize = new Size(760, 600);
        MinimumSize = new Size(480, 360);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;

        // Pan and zoom are available, but the preview cannot be painted over.
        var canvas = new CanvasControl(new EditorSession(result))
        {
            Dock = DockStyle.Fill,
            Tool = EditorTool.Pan,
            ShowGrid = false
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 56,
            Padding = new Padding(8),
            FlowDirection = FlowDirection.RightToLeft
        };
        var cancel = new Button
        {
            Text = "Отмена", Name = "CancelPlugin", DialogResult = DialogResult.Cancel,
            AutoSize = true, Height = 32
        };
        var apply = new Button
        {
            Text = "Применить", Name = "ApplyPlugin", DialogResult = DialogResult.OK,
            AutoSize = true, Height = 32
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(apply);
        var hint = new Label
        {
            Text = "Это копия. Исходное изображение изменится только после нажатия «Применить».",
            Dock = DockStyle.Top, Height = 48, Padding = new Padding(10)
        };
        Controls.Add(canvas);
        Controls.Add(hint);
        Controls.Add(buttons);
        AcceptButton = apply;
        CancelButton = cancel;
        Shown += (_, _) => canvas.FitToWindow();
    }
}
