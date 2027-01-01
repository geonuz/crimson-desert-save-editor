using System.Numerics;

namespace CDSE.App.Preview;

public enum FigureShot { Whole, Bust, Face, Back }

// Goes around a figure that stands on the floor in the middle.
public sealed class FigureCamera
{
    private const float FieldOfView = 26 * MathF.PI / 180, Nearest = 0.05f, Farthest = 60;
    private const float LeastDistance = 0.55f, MostDistance = 9, Above = 0.5f, Below = MathF.PI / 2 + 0.12f;
    // Of the height of the figure: where the middle of the picture is and how much of it is seen; then the way around, in full turns.
    private static readonly Dictionary<FigureShot, (float Middle, float Seen, float Around)> Shots = new()
    {
        [FigureShot.Whole] = (0.5f, 1.16f, -0.05f), [FigureShot.Bust] = (0.77f, 0.66f, -0.05f), [FigureShot.Face] = (0.93f, 0.27f, -0.04f), [FigureShot.Back] = (0.52f, 1.14f, 0.44f),
    };
    private Vector3 target;
    private float distance, down, height;

    // Which way around, in radians.
    public float Around { get; private set; }
    // Width of the picture by its height.
    public float Aspect { get; set; } = 1;
    public Vector3 Position => target + distance * new Vector3(MathF.Sin(down) * MathF.Sin(Around), MathF.Cos(down), MathF.Sin(down) * MathF.Cos(Around));
    public Matrix4x4 View => Matrix4x4.CreateLookAt(Position, target, Vector3.UnitY);
    public Matrix4x4 Projection => Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, Aspect, Nearest, Farthest);

    public void Look(FigureShot shot, float height)
    {
        // Arms and capes need some room at the sides; the camera stands a little in front of what it measures.
        const float narrowest = 1.15f, wholeWidth = 0.52f, partWidth = 0.8f, inFront = 0.25f, raised = 0.05f;
        var (middle, share, around) = Shots[shot];
        float half = MathF.Tan(FieldOfView / 2), seen = share * height, width = share >= 1 ? MathF.Max(narrowest, seen * wholeWidth) : seen * partWidth;
        float away = MathF.Max(seen, width / Aspect) / (2 * half) + inFront;
        this.height = height;
        target = new(0, middle * height, 0);
        Around = around * MathF.Tau;
        distance = away * MathF.Sqrt(1 + raised * raised);
        down = MathF.Acos(raised * away / distance);
    }

    // In radians.
    public void Turn(float around, float over) => (Around, down) = (Around + around, Math.Clamp(down + over, Above, Below));
    // steps: of a mouse wheel, towards the figure if positive.
    public void Approach(float steps) => distance = Math.Clamp(distance * MathF.Pow(0.9f, steps), LeastDistance, MostDistance);
    // share: of the height of the picture.
    public void Raise(float share) => target.Y = Math.Clamp(target.Y + share * 2 * distance * MathF.Tan(FieldOfView / 2), 0, height);
}
