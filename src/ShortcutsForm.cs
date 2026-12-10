using System.Drawing;
using System.Windows.Forms;

namespace HdmiViewer
{
    /// <summary>Okno „Skróty klawiszowe”: tabela klawisz → działanie, szerokość dopasowana do treści (bez zawijania).</summary>
    class ShortcutsForm : Form
    {
        static readonly string[,] Rows =
        {
            { "F11  ·  Alt+Enter  ·  dwuklik na obrazie", "pełny ekran" },
            { "Esc", "wyjście z pełnego ekranu" },
            { "F12", "zrzut klatki (PNG + schowek)" },
            { "Ctrl+M", "wycisz / włącz dźwięk" },
            { "Ctrl+T", "zawsze na wierzchu" },
            { "F5", "odśwież urządzenia i sygnał" },
            { "Kółko myszy nad obrazem", "głośność ±5%" },
            { "Prawy przycisk na obrazie", "menu opcji" },
            { "F1", "o programie" },
        };

        public ShortcutsForm(Icon appIcon)
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = "Skróty klawiszowe";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(16);
            if (appIcon != null) Icon = appIcon;

            float scale;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;

            TableLayoutPanel table = new TableLayoutPanel();
            table.AutoSize = true;
            table.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            table.ColumnCount = 2;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.Location = new Point(Padding.Left, Padding.Top);

            Font bold = new Font(Font, FontStyle.Bold);
            int gap = (int)(24 * scale);
            int rowCount = Rows.GetLength(0);
            table.RowCount = rowCount + 1;
            for (int i = 0; i < rowCount; i++)
            {
                Label key = new Label();
                key.Text = Rows[i, 0];
                key.Font = bold;
                key.AutoSize = true;
                key.Margin = new Padding(0, 4, gap, 4);
                Label action = new Label();
                action.Text = Rows[i, 1];
                action.AutoSize = true;
                action.Margin = new Padding(0, 4, 0, 4);
                table.Controls.Add(key, 0, i);
                table.Controls.Add(action, 1, i);
            }

            Button close = new Button();
            close.Text = "Zamknij";
            close.AutoSize = true;
            close.DialogResult = DialogResult.OK;
            close.Anchor = AnchorStyles.Right;
            close.Margin = new Padding(0, (int)(14 * scale), 0, 0);
            table.Controls.Add(close, 0, rowCount);
            table.SetColumnSpan(close, 2);

            Controls.Add(table);
            AcceptButton = close;
            CancelButton = close;
        }
    }
}
