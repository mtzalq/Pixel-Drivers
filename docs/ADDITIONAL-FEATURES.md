# Additional Features Backlog

Features in this document are **future proposals**, not part of the current implementation or the required first complete version. They must not delay the core project or change confirmed decisions unless the team explicitly approves them.

## AF-01 — Centralized, Traffic-Aware Signal Coordination

**Status:** Proposed / Deferred  
**Priority:** Optional enhancement  
**Suggested timing:** After the core simulation is complete and stable

### Idea

Introduce a city-level traffic controller that coordinates signal timing across multiple intersections instead of treating every intersection as an entirely isolated signal system.

The goal is to improve traffic flow between connected intersections and reduce queues that spill back onto nearby roads. The controller should consider both the state of each intersection and the available space on the road connecting it to the next intersection.

### Example scenario

1. Cars receive a green light at Intersection A.
2. The road segment between Intersection A and Intersection B is already congested.
3. The controller detects that the downstream road has insufficient available space.
4. Intersection B keeps the conflicting entry movement stopped until enough space becomes available.
5. Once the road can safely receive more cars, the controller allows the appropriate movement.

This avoids releasing more cars into a road segment that is already full.

### Proposed implementation direction

1. **Keep the current baseline working.** The existing per-intersection signal clocks remain the baseline until this feature is deliberately implemented.
2. **Add a city-level controller.** Create a TrafficController (or similarly named class) owned by the simulation/city layer. It coordinates intersections; it should not perform rendering.
3. **Represent road connections.** Identify which road segments connect intersections and track the queue or occupancy on each segment.
4. **Collect traffic state.** Each update, gather useful information such as queue length, occupied road space, and whether the downstream segment can accept more vehicles.
5. **Coordinate signal permissions.** The controller decides when a movement may be released, while each intersection remains responsible for applying its signal state.
6. **Preserve safety rules.** Never grant conflicting movements at the same intersection simultaneously. Do not release vehicles into a road segment when doing so would block the intersection. Use conservative thresholds and a safe fallback when traffic data is unavailable.
7. **Tune and visualize.** Compare queue lengths and waiting times with the existing fixed-timing behavior; optionally show controller decisions in the HUD.

### Possible responsibilities

- TrafficController: central coordination and high-level timing decisions.
- Intersection: intersection geometry and local signal presentation/state.
- RoadSegment (or equivalent): connection between intersections and available capacity/occupancy.
- TrafficMetrics: queue length, occupancy, and waiting-time measurements.

These are suggested responsibilities, not a finalized class design. The implementation should fit the architecture at the time this feature is started.

### Acceptance criteria

- The current single-intersection simulation still works.
- With multiple connected intersections, the controller can identify a congested downstream road.
- The upstream release is delayed when the downstream segment cannot accept more cars.
- Conflicting directions at an intersection are never given permission simultaneously.
- Vehicles do not intentionally enter an occupied intersection or a full downstream segment.
- The simulation remains stable when traffic measurements are missing or no connected segment is found.
- A simple comparison demonstrates whether coordination reduces queue spillback or waiting time.

### Out of scope for the first version

- Real-world traffic prediction or machine learning.
- External sensors, live traffic feeds, or networking.
- Complex route planning or city-wide pathfinding.
- Claims of guaranteeing real-world accident prevention.

### Notes

This is an advanced simulation enhancement, not a prerequisite for the current project. The first version should stay focused on completing and testing the agreed core features. Revisit this proposal only when the team has time and the existing traffic behavior is stable.
