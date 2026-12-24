using OpenTK.Mathematics;
using PixelDrivers.Scene;

namespace PixelDrivers.Simulation;

/// <summary>The four travel headings used by the lane network.</summary>
public enum Heading
{
    East,
    West,
    South,
    North
}

/// <summary>
/// One straight piece of a route. Turning segments will be added as a
/// separate feature; Feature 1 intentionally contains straight routes only.
/// </summary>
public sealed class LineSegment
{
    public LineSegment(Vector2 from, Vector2 to)
    {
        From = from;
        To = to;
        Length = Vector2.Distance(from, to);
    }

    public Vector2 From { get; }
    public Vector2 To { get; }
    public float Length { get; }

    public Vector2 PointAt(float distance)
    {
        float t = Length <= 0f ? 0f : Math.Clamp(distance / Length, 0f, 1f);
        return Vector2.Lerp(From, To, t);
    }

    public Vector2 Tangent => Length <= 0f ? Vector2.UnitX : (To - From) / Length;
}

/// <summary>
/// A fixed path through the city. A car stores how far it has travelled
/// along this route instead of storing separate horizontal/vertical motion.
/// Distances refer to the centre of the car.
/// </summary>
public sealed class Route
{
    private readonly LineSegment[] _segments;
    private readonly float[] _segmentStarts;

    public Route(
        string laneId,
        Heading heading,
        IReadOnlyList<Vector2> points,
        IReadOnlyList<SignalStop> signalStops)
    {
        if (points.Count < 2)
            throw new ArgumentException("A route needs at least two points.", nameof(points));

        LaneId = laneId;
        Heading = heading;
        SignalStops = signalStops.OrderBy(stop => stop.Distance).ToArray();

        _segments = new LineSegment[points.Count - 1];
        _segmentStarts = new float[_segments.Length];

        float total = 0f;
        for (int i = 0; i < _segments.Length; i++)
        {
            _segmentStarts[i] = total;
            _segments[i] = new LineSegment(points[i], points[i + 1]);
            total += _segments[i].Length;
        }

        Length = total;
    }

    public string LaneId { get; }
    public Heading Heading { get; }
    public float Length { get; }
    public Vector2 Start => _segments[0].From;
    public Vector2 End => _segments[^1].To;

    /// <summary>
    /// Stop points along this route, one per intersection passed.
    /// Distances refer to the car centre.
    /// </summary>
    public IReadOnlyList<SignalStop> SignalStops { get; }

    public bool IsEastWest => Heading is Heading.East or Heading.West;

    public Vector2 PointAt(float distance)
    {
        float clamped = Math.Clamp(distance, 0f, Length);
        int index = SegmentIndexAt(clamped);
        return _segments[index].PointAt(clamped - _segmentStarts[index]);
    }

    public float TangentAngleAt(float distance)
    {
        float clamped = Math.Clamp(distance, 0f, Length);
        Vector2 tangent = _segments[SegmentIndexAt(clamped)].Tangent;
        return MathF.Atan2(tangent.Y, tangent.X);
    }

    private int SegmentIndexAt(float distance)
    {
        for (int i = _segments.Length - 1; i >= 0; i--)
        {
            if (distance >= _segmentStarts[i])
                return i;
        }

        return 0;
    }
}

/// <summary>Where a route must stop for one configured intersection.</summary>
public readonly record struct SignalStop(Intersection Intersection, float Distance);
