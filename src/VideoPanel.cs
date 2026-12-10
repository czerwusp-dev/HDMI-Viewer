using System;
using System.Drawing;
using System.Windows.Forms;

namespace HdmiViewer
{
    /// <summary>Okno-host dla VMR9 w trybie windowless.</summary>
    class VideoPanel : Control
    {
        CaptureEngine engine;
        string message = "";

        public VideoPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque |
                     ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Black;
            ForeColor = Color.FromArgb(200, 200, 200);
            Font = new Font("Segoe UI", 12f);
        }

        public CaptureEngine Engine
        {
            get { return engine; }
            set
            {
                engine = value;
                UpdateVideoPosition();
                Invalidate();
            }
        }

        public string Message
        {
            get { return message; }
            set
            {
                message = value ?? "";
                Invalidate();
            }
        }

        bool HasVideo
        {
            get { return engine != null && engine.IsRunning; }
        }

        public void UpdateVideoPosition()
        {
            if (HasVideo && IsHandleCreated) engine.SetVideoPosition(ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (HasVideo)
            {
                IntPtr hdc = e.Graphics.GetHdc();
                try
                {
                    engine.Repaint(Handle, hdc);
                }
                finally
                {
                    e.Graphics.ReleaseHdc(hdc);
                }
                return;
            }

            e.Graphics.Clear(Color.Black);
            if (message.Length > 0)
            {
                Rectangle r = ClientRectangle;
                r.Inflate(-20, -20);
                TextRenderer.DrawText(e.Graphics, message, Font, r, ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateVideoPosition();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Focused) Focus();
            base.OnMouseDown(e);
        }
    }
}
