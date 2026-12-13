using GKeyboard;

namespace GKeyboard.App.UI;

/// <summary>Compact RGB picker matching the app theme.</summary>
public sealed class ColorPickerForm : Form
{
    private readonly RSlider _red = new() { Maximum = 255, Step = 1 };
    private readonly RSlider _green = new() { Maximum = 255, Step = 1 };
    private readonly RSlider _blue = new() { Maximum = 255, Step = 1 };
    private readonly Label _value = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, ForeColor = Theme.Muted };
    private readonly Panel _preview = new();

    public Rgb SelectedColor { get; private set; }

    public ColorPickerForm(Rgb initial)
    {
        Text = "Pick colour";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = Theme.Background;
        ForeColor = Theme.Fore;
        AutoScaleMode = AutoScaleMode.None;

        SelectedColor = initial;
        BuildUi(initial);
    }

    private void BuildUi(Rgb initial)
    {
        int pad = Theme.S(this, 14);
        int width = Theme.S(this, 340);
        int row = Theme.S(this, 34);
        ClientSize = new Size(width, Theme.S(this, 230));

        _red.Value = initial.R;
        _green.Value = initial.G;
        _blue.Value = initial.B;

        int y = pad;
        foreach (var (label, slider) in new[] { ("R", _red), ("G", _green), ("B", _blue) })
        {
            Controls.Add(new Label
            {
                Text = label,
                ForeColor = Theme.Fore,
                BackColor = Theme.Background,
                Location = new Point(pad, y + Theme.S(this, 5)),
                Size = new Size(Theme.S(this, 18), Theme.S(this, 20)),
            });
            slider.Location = new Point(pad + Theme.S(this, 22), y);
            slider.Size = new Size(Theme.S(this, 220), Theme.S(this, 24));
            slider.ValueChanged += (_, _) => UpdateColor();
            Controls.Add(slider);
            y += row;
        }

        _preview.Location = new Point(pad, y + Theme.S(this, 4));
        _preview.Size = new Size(Theme.S(this, 120), Theme.S(this, 52));
        _preview.BackColor = Color.FromArgb(initial.ToArgb());
        Controls.Add(_preview);

        _value.Location = new Point(pad + Theme.S(this, 130), y + Theme.S(this, 16));
        _value.Size = new Size(Theme.S(this, 120), Theme.S(this, 24));
        Controls.Add(_value);

        var ok = new RButton { Text = "Apply", DialogResult = DialogResult.OK };
        ok.SetBounds(width - pad - Theme.S(this, 90), ClientSize.Height - pad - Theme.S(this, 32), Theme.S(this, 90), Theme.S(this, 32));
        ok.Click += (_, _) => SelectedColor = CurrentColor();
        Controls.Add(ok);

        var cancel = new RButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
        cancel.SetBounds(width - pad - Theme.S(this, 190), ClientSize.Height - pad - Theme.S(this, 32), Theme.S(this, 90), Theme.S(this, 32));
        Controls.Add(cancel);
        CancelButton = cancel;
        AcceptButton = ok;

        UpdateColor();
    }

    private Rgb CurrentColor() => new((byte)_red.Value, (byte)_green.Value, (byte)_blue.Value);

    private void UpdateColor()
    {
        var color = CurrentColor();
        _preview.BackColor = Color.FromArgb(color.ToArgb());
        _value.Text = "#" + color.ToHex();
    }
}
