// API UI Toolkit apparues après Unity 2021.3 (Painter2D : 2022.1), absentes des DLL de référence
// 2021.3 : surface minimale pour compiler hors éditeur (tools/ci/ci.py compile).
namespace UnityEngine.UIElements
{
    public enum LineJoin { Miter, Bevel, Round }
    public enum LineCap { Butt, Round }
    public enum ArcDirection { Clockwise, CounterClockwise }
    public enum FillRule { NonZero, OddEven }

    public class Painter2D
    {
        public float lineWidth { get; set; }
        public Color strokeColor { get; set; }
        public Color fillColor { get; set; }
        public LineJoin lineJoin { get; set; }
        public LineCap lineCap { get; set; }
        public float miterLimit { get; set; }
        public void BeginPath() { }
        public void ClosePath() { }
        public void MoveTo(Vector2 p) { }
        public void LineTo(Vector2 p) { }
        public void ArcTo(Vector2 p1, Vector2 p2, float radius) { }
        public void Arc(Vector2 center, float radius, Angle startAngle, Angle endAngle, ArcDirection direction = ArcDirection.Clockwise) { }
        public void BezierCurveTo(Vector2 p1, Vector2 p2, Vector2 p3) { }
        public void QuadraticCurveTo(Vector2 p1, Vector2 p2) { }
        public void Stroke() { }
        public void Fill(FillRule fillRule = FillRule.NonZero) { }
    }
}
