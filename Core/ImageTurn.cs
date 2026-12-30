using System;

namespace Novasnap
{
    /// <summary>画像の向き。左右に返してから、時計回りに Angle 度回す（Angle は -180 より大きく 180 以下）</summary>
    public readonly record struct ImageTurn(double Angle, bool Flipped)
    {
        public bool IsNone => !Flipped && Angle == 0;

        /// <summary>90° 刻み（画素を混ぜずに回せる）</summary>
        public bool IsRightAngle => Angle % 90 == 0;

        public ImageTurn Rotate(double degrees) => new(Normalize(Angle + degrees), Flipped);

        // 返すのは「今見えている形」に対して。回してある時は角度の向きも返る
        public ImageTurn FlipHorizontal() => new(Normalize(-Angle), !Flipped);

        public ImageTurn FlipVertical() => new(Normalize(180 - Angle), !Flipped);

        public static double Normalize(double angle)
        {
            angle = Math.Round(angle % 360, 2);
            if (angle > 180) angle -= 360;
            else if (angle <= -180) angle += 360;
            return angle == 0 ? 0 : angle;
        }

        /// <summary>回した画像がちょうど入る大きさ（画素）</summary>
        public (int Width, int Height) Size(int width, int height)
        {
            double r = Angle * Math.PI / 180;
            double cos = Math.Abs(Math.Cos(r)), sin = Math.Abs(Math.Sin(r));
            // 90° の時に誤差で 1 画素増えないようにする
            int Up(double v) => Math.Max(1, (int)Math.Ceiling(v - 1e-6));
            return (Up(width * cos + height * sin), Up(width * sin + height * cos));
        }
    }
}
