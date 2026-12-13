using System.ComponentModel;
using PixelArt.Core;

namespace PixelArt.App;

public sealed class GenerationDialog : Form
{
    private readonly ProjectGeneratorPlugin plugin;
    private readonly CancellationTokenSource cancellation = new();
    private readonly Label status = new() { Name = "GenerationStatus", Dock = DockStyle.Top, Height = 100, Padding = new Padding(16) };
    private readonly ProgressBar progressBar = new() { Name = "GenerationProgress", Dock = DockStyle.Top, Height = 26 };
    private readonly Button cancel = new() { Name = "CancelGeneration", Text = "Остановить", AutoSize = true, Height = 34 };
    private bool running;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PixelDocument? Document { get; private set; }

    public GenerationDialog(ProjectGeneratorPlugin plugin)
    {
        this.plugin = plugin;
        Text = "Генерация / " + plugin.Name;
        Name = "GenerationDialog";
        ClientSize = new Size(520, 210);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = MaximizeBox = false;
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(12),
            FlowDirection = FlowDirection.RightToLeft
        };
        buttons.Controls.Add(cancel);
        Controls.Add(progressBar);
        Controls.Add(status);
        Controls.Add(buttons);
        cancel.Click += (_, _) =>
        {
            if (running) RequestCancellation();
            else Close();
        };
        Shown += async (_, _) => await GenerateAsync();
    }

    private async Task GenerateAsync()
    {
        running = true;
        bool completed = false;
        bool cancelled = false;
        status.Text = "Подготовка генерации. Изображение будет создано в фоновом потоке.";
        var progress = new Progress<GenerationProgress>(value =>
        {
            if (IsDisposed || !running || cancellation.IsCancellationRequested) return;
            progressBar.Maximum = Math.Max(1, value.TotalSteps);
            progressBar.Value = Math.Clamp(value.CompletedSteps, 0, progressBar.Maximum);
            status.Text = $"{value.Message}\nШаг {value.CompletedSteps} из {value.TotalSteps}";
        });
        try
        {
            var document = await plugin.GenerateAsync(progress, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (!IsDisposed) Document = document;
            completed = true;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            cancelled = true;
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                status.Text = "Не удалось сгенерировать изображение:\n" + ex.Message;
                cancel.Text = "Закрыть";
                cancel.Enabled = true;
            }
        }
        finally
        {
            running = false;
            cancellation.Dispose();
        }
        if (IsDisposed) return;
        if (completed || cancelled)
        {
            DialogResult = completed ? DialogResult.OK : DialogResult.Cancel;
            Close();
        }
    }

    private void RequestCancellation()
    {
        if (cancellation.IsCancellationRequested) return;
        status.Text = "Остановка генерации…\nПроект не будет создан.";
        cancel.Enabled = false;
        cancellation.Cancel();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (running) RequestCancellation();
            else Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (running)
        {
            e.Cancel = true;
            RequestCancellation();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (running) cancellation.Cancel();
            else cancellation.Dispose();
        }
        base.Dispose(disposing);
    }
}
