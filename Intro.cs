using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed class Intro : Form {
    readonly Stopwatch clock = new Stopwatch();
    readonly Timer timer = new Timer { Interval = 16 };

    public Intro() {
        Text = "力学实验室";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(760, 420);
        BackColor = Color.Black;
        DoubleBuffered = true;
        KeyPreview = true;
        timer.Tick += delegate {
            if (clock.ElapsedMilliseconds >= 2200) Close();
            else Invalidate();
        };
        Shown += delegate { clock.Start(); timer.Start(); };
        MouseDown += delegate { Close(); };
        KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Escape) Close();
        };
    }

    protected override void Dispose(bool disposing) {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e) {
        DrawFrame(e.Graphics, ClientSize, clock.Elapsed.TotalSeconds);
    }

    static float Ease(double time) {
        double t = Math.Max(0, Math.Min(1, time));
        return (float)(t * t * (3 - 2 * t));
    }

    static PointF Position(float t) {
        return new PointF(202 + 356 * t, 191 - 336 * t * (1 - t));
    }

    static void Arrow(Graphics g, PointF start, float dx, float dy, Color color) {
        using (var pen = new Pen(color, 2))
        using (var head = new AdjustableArrowCap(4, 5)) {
            pen.CustomEndCap = head;
            g.DrawLine(pen, start.X, start.Y, start.X + dx, start.Y + dy);
        }
    }

    static void DrawFrame(Graphics g, Size size, double time) {
        g.Clear(Color.Black);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = Math.Min(size.Width / 760f, size.Height / 420f);
        g.TranslateTransform((size.Width - 760 * scale) / 2, (size.Height - 420 * scale) / 2);
        g.ScaleTransform(scale, scale);
        float progress = (float)Math.Min(1, time / 1.35);
        var gold = Color.FromArgb(245, 192, 102);
        var ball = Position(progress);
        using (var path = new Pen(Color.FromArgb(115, gold), 1.5f))
        using (var dots = new SolidBrush(gold)) {
            if (progress > 0) {
                var start = Position(0);
                var first = new PointF(start.X + 356 * progress / 3, start.Y - 112 * progress);
                var second = new PointF(ball.X - 356 * progress / 3, ball.Y - 112 * progress * (2 * progress - 1));
                g.DrawBezier(path, start, first, second, ball);
            }
            for (int i = 0; i <= 12 && i / 12f <= progress; i++) {
                var p = Position(i / 12f);
                g.FillEllipse(dots, p.X - 2, p.Y - 2, 4, 4);
            }
            Arrow(g, ball, 46, 43 * (2 * progress - 1), Color.FromArgb(121, 212, 220));
            Arrow(g, ball, 0, 39, gold);
            g.FillEllipse(Brushes.White, ball.X - 6, ball.Y - 6, 12, 12);
        }
        int opacity = (int)(255 * Ease((time - .4) / .62));
        using (var title = new Font("Microsoft YaHei UI", 40, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var subtitle = new Font("Segoe UI", 14, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var white = new SolidBrush(Color.FromArgb(opacity, 255, 250, 238)))
        using (var accent = new SolidBrush(Color.FromArgb(opacity, gold)))
        using (var center = new StringFormat { Alignment = StringAlignment.Center }) {
            g.DrawString("力 学 实 验 室", title, white, 380, 248 - opacity * .05f, center);
            g.DrawString("M E C H A N I C S    L A B", subtitle, accent, 380, 303, center);
        }
        using (var fade = new SolidBrush(Color.FromArgb((int)(255 * Ease((time - 1.85) / .35)), Color.Black)))
            g.FillRectangle(fade, 0, 0, 760, 420);
    }

    public static void SavePreview() {
        using (var image = new Bitmap(760, 420))
        using (var g = Graphics.FromImage(image)) {
            DrawFrame(g, image.Size, 1.5);
            image.Save("intro.png");
        }
    }
}
