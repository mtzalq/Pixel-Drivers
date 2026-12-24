namespace PixelDrivers.Scene;

/// <summary>
/// Single source of truth for approach furniture geometry (Layer 07).
/// All distances are pixels measured upstream from the intersecting
/// road edge along the direction of travel, so City markings, the
/// signal renderer, route stop points, and the self-test cannot drift
/// apart. Order from the intersection outward:
/// crosswalk 8-44, stop line 52-58, stopped bumper 62, signal face
/// centre 74 (face spans 63-85), direction arrow centre ~117.
/// </summary>
public static class ApproachGeometry
{
    /// <summary>Right-hand lane centre offset from the road centreline.</summary>
    public const float LaneOffset = 35f;

    public const float CrosswalkNear = 8f;
    public const float CrosswalkFar = 44f;

    public const float StopLineNear = 52f;
    public const float StopLineFar = 58f;
    public const float StopLineThickness = StopLineFar - StopLineNear; // 6

    /// <summary>Front bumper of a car stopped at the line: clear of the
    /// crosswalk (44) and of the signal face downstream edge (63).</summary>
    public const float StoppedBumperBeforeEdge = 62f;

    /// <summary>Route stop distance is measured at the car centre.</summary>
    public const float StopCentreBeforeRoad =
        StoppedBumperBeforeEdge + Car.Length * 0.5f; // 98 with the 72 px Layer 09 car

    public const float FaceCentreBeforeEdge = 74f;
    public const float FaceSpan = 56f;
    public const float FaceThickness = 22f;
    public const float LampRadius = 8f;
    public const float LampOffset = 18f;

    public const float ArrowMaxLength = 44f;
    public const float ArrowMaxWidth = 22f;
    /// <summary>Preferred arrow centre; clamped into the free block.</summary>
    public const float ArrowCentreBeforeEdge = 117f;

    /// <summary>Centre line ends just upstream of the stop line.</summary>
    public const float CentreLineExclusion = 62f;
    /// <summary>Edge line ends just upstream of the crosswalk.</summary>
    public const float EdgeLineExclusion = 48f;
    /// <summary>Centre-line stubs shorter than this are suppressed.</summary>
    public const float MinimumCentreStub = 40f;
}
