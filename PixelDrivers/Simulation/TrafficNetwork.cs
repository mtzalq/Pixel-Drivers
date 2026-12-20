using OpenTK.Mathematics;
using PixelDrivers.Scene;

namespace PixelDrivers.Simulation;

/// <summary>
/// Lane network built from the configurable City road/intersection model
/// preserved from feature/configurable-intersections.
///
/// Current configuration: one horizontal road and one vertical road, so
/// this builds four straight right-hand routes for the one intersection.
/// Adding a road definition later creates its intersections in City and
/// route stop points here; car acceleration, braking, and queueing do not
/// change.
///
/// Traffic keeps to the right. Screen Y increases downwards, therefore:
/// eastbound uses the south lane, westbound the north lane,
/// southbound the west lane, and northbound the east lane.
/// </summary>
public sealed class TrafficNetwork
{
    private const float LaneOffset = ApproachGeometry.LaneOffset;

    // Routes run far into the drawn extension beyond the core so cars
    // can spawn/despawn off-screen at any fill-window aspect; the
    // simulation picks the actual spawn/despawn points from the
    // current visible world rect.
    private const float OutsideMargin = City.Extension;

    // Shared approach geometry: stopped bumper 62 px before the road
    // edge (clear of crosswalk and signal face); route distance is
    // measured at the car centre.
    private const float StopCentreBeforeRoad = ApproachGeometry.StopCentreBeforeRoad;

    public TrafficNetwork(City city)
    {
        City = city;
        var routes = new List<Route>();

        foreach (var (y0, y1) in city.HorizontalRoads)
        {
            float centreY = (y0 + y1) * 0.5f;
            var onRoad = city.Intersections
                .Where(i => i.HorizontalRoad == (y0, y1)).ToList();
            routes.Add(BuildEastRoute(centreY + LaneOffset, onRoad));
            routes.Add(BuildWestRoute(centreY - LaneOffset, onRoad));
        }

        foreach (var (x0, x1) in city.VerticalRoads)
        {
            float centreX = (x0 + x1) * 0.5f;
            var onRoad = city.Intersections
                .Where(i => i.VerticalRoad == (x0, x1)).ToList();
            routes.Add(BuildSouthRoute(centreX - LaneOffset, onRoad));
            routes.Add(BuildNorthRoute(centreX + LaneOffset, onRoad));
        }

        StraightRoutes = routes;
    }

    public City City { get; }
    public IReadOnlyList<Intersection> Intersections => City.Intersections;
    public IReadOnlyList<Route> StraightRoutes { get; }

    private static Route BuildEastRoute(float laneY, IReadOnlyList<Intersection> intersections)
    {
        float startX = -OutsideMargin;
        SignalStop[] stops = intersections
            .Select(i => new SignalStop(i, i.VerticalRoad.X0 - StopCentreBeforeRoad - startX))
            .ToArray();

        return new Route(
            $"east-{laneY:0}",
            Heading.East,
            new[] { new Vector2(startX, laneY), new Vector2(City.Width + OutsideMargin, laneY) },
            stops);
    }

    private static Route BuildWestRoute(float laneY, IReadOnlyList<Intersection> intersections)
    {
        float startX = City.Width + OutsideMargin;
        SignalStop[] stops = intersections
            .Select(i => new SignalStop(i, startX - (i.VerticalRoad.X1 + StopCentreBeforeRoad)))
            .ToArray();

        return new Route(
            $"west-{laneY:0}",
            Heading.West,
            new[] { new Vector2(startX, laneY), new Vector2(-OutsideMargin, laneY) },
            stops);
    }

    private static Route BuildSouthRoute(float laneX, IReadOnlyList<Intersection> intersections)
    {
        float startY = -OutsideMargin;
        SignalStop[] stops = intersections
            .Select(i => new SignalStop(i, i.HorizontalRoad.Y0 - StopCentreBeforeRoad - startY))
            .ToArray();

        return new Route(
            $"south-{laneX:0}",
            Heading.South,
            new[] { new Vector2(laneX, startY), new Vector2(laneX, City.Height + OutsideMargin) },
            stops);
    }

    private static Route BuildNorthRoute(float laneX, IReadOnlyList<Intersection> intersections)
    {
        float startY = City.Height + OutsideMargin;
        SignalStop[] stops = intersections
            .Select(i => new SignalStop(i, startY - (i.HorizontalRoad.Y1 + StopCentreBeforeRoad)))
            .ToArray();

        return new Route(
            $"north-{laneX:0}",
            Heading.North,
            new[] { new Vector2(laneX, startY), new Vector2(laneX, -OutsideMargin) },
            stops);
    }
}
