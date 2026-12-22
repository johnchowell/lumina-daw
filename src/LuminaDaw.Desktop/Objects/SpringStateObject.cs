namespace LuminaDaw.Desktop.Objects;

/// <summary>Critically damped spring state for smooth 60–120 FPS UI animations.</summary>
public sealed class SpringStateObject
{
    public double Value { get; set; }
    public double Target { get; set; }
    public double Velocity { get; set; }

    public SpringStateObject(double initial = 0.0)
    {
        Value = Target = initial;
    }

    public double Step(double dt, double stiffness = 180.0, double damping = 22.0)
    {
        dt = Math.Clamp(dt, 0.001, 0.05);
        double force = (Target - Value) * stiffness;
        double accel = force - Velocity * damping;
        Velocity += accel * dt;
        Value += Velocity * dt;
        if (Math.Abs(Target - Value) < 0.0005 && Math.Abs(Velocity) < 0.0005)
        {
            Value = Target;
            Velocity = 0.0;
        }
        return Value;
    }
}
