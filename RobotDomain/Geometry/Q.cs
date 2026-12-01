using System.Diagnostics;
using System.Numerics;
using Generic;
using UnitsNet;
using UnitsNet.Units;
using static System.Math;
using static Generic.UnitsNetExtensions;

namespace RobotDomain.Geometry;

/// <summary>
/// Rotation Quaternion
///
/// Based on:
/// https://danceswithcode.net/engineeringnotes/quaternions/quaternions.html
/// </summary>
public record Q
{
    public double W { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    
    // Any Qaternion value above 1.0 should be impossible. 
    static readonly double AbsurdValue = 1.1;

    /// <summary>Rotation Quaternion</summary>
    /// <remarks>
    /// Based on:
    /// https://danceswithcode.net/engineeringnotes/quaternions/quaternions.html
    /// </remarks>
    public Q(double W, double X, double Y, double Z)
    {
        this.W = W;
        this.X = X;
        this.Y = Y;
        this.Z = Z;
        
        ValidateValues();
    }

    void ValidateValues()
    {
        if (double.IsNaN(W)|| double.IsNaN(X)|| double.IsNaN(Y) || double.IsNaN(Z))
            throw new ArgumentException($"Cannot create {nameof(Q)} with NaN values: {this}");
            
        if (Abs(W) > AbsurdValue || Abs(X) > AbsurdValue || Abs(Y) > AbsurdValue || Abs(Z) > AbsurdValue)
            throw new ArgumentException($"Cannot create {nameof(Q)} with absurd values, i.e abs(v) > {AbsurdValue}, got: {this}");
    }

    /// <summary>
    /// The angle of the shorter rotation this quaternion represents, from 0 to half a revolution.
    /// q and −q give the same angle. Paired with <see cref="Axis"/>.
    /// </summary>
    // A quaternion holds half its rotation angle: W = cos(θ/2). |W| picks the shorter of the two rotations
    // q and −q represent, and the cap at 1 keeps a quaternion rounded just past unit length from giving NaN.
    public Angle Angle => Angle.FromRadians(2.0 * Acos(Min(1.0, Abs(W)))).ToUnit(AngleUnit.Revolution);

    /// <summary>
    /// The unit axis of the shorter rotation this quaternion represents, so that rotating by <see cref="Angle"/>
    /// about it gives this rotation. <see cref="Vector3.UnitZ"/> for the identity.
    /// </summary>
    // Flipped with W, so the axis matches the angle of the shorter rotation.
    public Vector3 Axis => Xyz.Length() > 1e-10 ? Vector3.Normalize(W < 0 ? -Xyz : Xyz) : Vector3.UnitZ;

    Vector3 Xyz => new((float)X, (float)Y, (float)Z);
    
    public static Q Unit => new(W: 1.0, X: 0.0, Y: 0.0, Z: 0.0);

    public static Q FromRpy(Rpy rpy)
    {
        Angle halfYaw = rpy.Y / 2.0;
        Angle halfPitch = rpy.P / 2.0;
        Angle halfRoll = rpy.R / 2.0;

        var cy = Cos(halfYaw.Radians);
        var sy = Sin(halfYaw.Radians);
        var cp = Cos(halfPitch.Radians);
        var sp = Sin(halfPitch.Radians);
        var cr = Cos(halfRoll.Radians);
        var sr = Sin(halfRoll.Radians);

        return new(
            W: cr * cp * cy + sr * sp * sy,
            X: sr * cp * cy - cr * sp * sy,
            Y: cr * sp * cy + sr * cp * sy,
            Z: cr * cp * sy - sr * sp * cy
        );
    }

    public static Q operator +(Q a, Q b)
    {
        var relativeRotation = Quaternion.Multiply(a.ToNumericsQ(), b.ToNumericsQ());
        return FromNumericsQ(relativeRotation);
    }

    public static Q operator -(Q a, Q b)
    {
        var relativeRotation = Quaternion.Multiply(Quaternion.Inverse(a.ToNumericsQ()), b.ToNumericsQ());
        return FromNumericsQ(relativeRotation);
    }
    
    public static Q operator -(Q q)
    {
        return new Q(-q.W, -q.X, -q.Y, -q.Z);
    }

    public static Q operator *(Q q, double multiplier)
    {
        return FromAxisAngle(q.Axis, q.Angle * multiplier);
    }

    public static Q FromAxisAngle(Vector3 axis, Angle angle)
    {
        return FromNumericsQ(Quaternion.CreateFromAxisAngle(axis, (float)angle.Radians));
    }

    Q Normalize()
    {
        var magnitude = Sqrt(W * W + X * X + Y * Y + Z * Z);
        return new(W / magnitude, X / magnitude, Y / magnitude, Z / magnitude);
    }

    /// <summary>
    /// Returns <paramref name="xyz"/> rotated by this rotation. The magnitude of <paramref name="xyz"/> is unrestricted.
    /// </summary>
    public Xyz Rotate(Xyz xyz)
    {
        // The position is rotated as a vector and never wrapped in a Q, which would be validated as a rotation.
        // Computed in float precision, because System.Numerics offers no double-precision quaternion.
        var rotated = Vector3.Transform(xyz.AsVector3Meters(), Normalize().ToNumericsQ());

        return new Xyz(rotated.X, rotated.Y, rotated.Z);
    }

    public static Q Inverse(Q q) => FromNumericsQ(Quaternion.Inverse(q.ToNumericsQ()));
    
    /// <summary>
    /// Just because it hasn't been mentioned. Since quaternions used for spatial orientation are always unit length
    /// (or should be), the following will also work.
    ///
    ///    |q1⋅q2|>1−ϵ
    ///
    /// where ϵ (epsilon) is some fudge factor to allow for small errors due to limited floating point precision.
    /// If (and only if) both quaternions represent the same orientation then q1=±q2, and thus q1⋅q2=±.
    /// If you want to make sure they're the same rotation (rather than just orientation), then remove the absolute value.
    ///
    /// Inspired by: https://gamedev.stackexchange.com/a/75108
    /// </summary>
    public bool IsOrientationAlmostEqual(Q other, double precision = 0.00001)
    {
        return Abs(Dot(other)) > 1.0 - precision;
    }

    public bool IsRotationAlmostEqual(Q other, double precision = 0.00001)
    {
        return Dot(other) > 1.0 - precision;
    }

    public float Dot(Q other)
    {
        return Quaternion.Dot(ToNumericsQ(), other.ToNumericsQ());
    }

    static Q FromNumericsQ(Quaternion nq)
    {
        return new(
            W: nq.W, 
            X: nq.X, 
            Y: nq.Y, 
            Z: nq.Z);
    }

    Quaternion ToNumericsQ()
    {
        return new(
            x: (float)X,
            y: (float)Y,
            z: (float)Z,
            w: (float)W);
    }
    
    public override string ToString()
    {
        return $"[[Angle: {Angle,6:F3}, Axis: {Axis.ToShortString()}] "
            + $"[W: {W ,6:F3}, X: {X ,6:F3}, Y: {Y,6:F3}, Z: {Z,6:F3}]]";
    }

    /// <summary>
    /// Returns a unit rotation about a random axis, by a random angle between −<paramref name="maxRotation"/> and
    /// +<paramref name="maxRotation"/>. Uses a new unseeded generator, so results are not reproducible.
    /// </summary>
    public static Q Random(Angle maxRotation)
    {
        Random random = new();

        return FromAxisAngle(RandomUnitAxis(random), maxRotation * random.NextDoubleNeg1ToPos1());
    }

    static Vector3 RandomUnitAxis(Random random)
    {
        // FromAxisAngle needs a unit axis, or the quaternion it returns is not unit length.
        // Rejecting draws outside the unit ball (or too near its centre to normalize) makes the direction uniform.
        while (true)
        {
            var candidate = new Vector3(
                (float)random.NextDoubleNeg1ToPos1(),
                (float)random.NextDoubleNeg1ToPos1(),
                (float)random.NextDoubleNeg1ToPos1());
            var length = candidate.Length();

            if (length is > 1e-3f and <= 1f)
                return candidate / length;
        }
    }
}
