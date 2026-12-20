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

## AF-02 — Traffic-Aware Vehicle Behavior and Explainable Decisions

**Status:** Proposed / Deferred  
**Priority:** Optional enhancement  
**Suggested timing:** After the current vehicle movement and signal behavior are understood, stable, and tested

### Idea

Allow each vehicle to adapt its speed and driving behavior based on upcoming road conditions, rather than moving at one fixed speed and reacting only when it reaches a stop line.

A vehicle may increase its speed gradually when the next intersections on its route are green and the road beyond them has enough free space. It should not accelerate simply because one signal is green if a downstream red signal or queue would cause it to stop immediately.

### Example scenario

1. A vehicle checks the next relevant intersections on its route.
2. The next two signals are green and the road segments beyond them are sufficiently clear.
3. The vehicle may gradually increase speed, within a configured speed limit.
4. If the second intersection is red, or traffic beyond it is congested, the vehicle maintains or reduces speed instead.
5. If a stop is required, the vehicle slows safely and stops before the stop line.

### Explainable decisions

Every behavior change should have an identifiable reason. A future DrivingDecision (or equivalent) could represent both the chosen action and its explanation.

Example decision labels:

| Decision | Example reason |
| --- | --- |
| Increase speed | Next two relevant signals are green and downstream road space is available. |
| Maintain speed | Current route is clear; no reason to change speed. |
| Reduce speed | A signal change, queue, or downstream congestion is approaching. |
| Stop | The relevant signal is red or the vehicle must yield. |
| Maintain distance | The vehicle ahead is too close. |

The explanation should be available for debugging or visualization, for example through a simple on-screen status/debug view. The exact presentation can be decided during implementation.

### Proposed implementation direction

1. **Keep movement separate from decision-making.** The vehicle remains responsible for applying movement over time.
2. **Introduce a decision representation.** A DrivingDecision (or equivalent) stores the selected behavior and a human-readable reason.
3. **Evaluate the route ahead.** A DrivingBehavior (or equivalent) examines relevant upcoming intersections, signal states, road occupancy, and vehicles ahead.
4. **Adjust speed gradually.** Use acceleration/deceleration rather than instantly changing speed; enforce a maximum speed and safe stopping distance.
5. **Respect downstream conditions.** A green signal alone is not sufficient to accelerate if the next road segment cannot receive the vehicle.
6. **Make decisions inspectable.** Keep the reason associated with the decision so the team can understand why a vehicle accelerated, slowed, or stopped.

These names and responsibilities are conceptual suggestions, not a finalized class design.

### Acceptance criteria

- Vehicles can adapt speed based on more than one upcoming relevant intersection.
- A vehicle does not accelerate into a known red signal or a congested downstream segment.
- Speed changes are gradual and remain within configured limits.
- Vehicles preserve safe spacing and can stop before a required stop line.
- Each non-default behavior change has an inspectable reason.
- The existing baseline behavior remains available for comparison.

### Out of scope for the first version

- Machine-learning-based driving decisions.
- Real-world autonomous-driving claims or guarantees.
- Complex route planning or vehicle-to-vehicle communication.

### Notes

This proposal is for future exploration only. It does not change the current Car.Update or FindStopLine implementation and must not interrupt the team's current goal of understanding the existing code before deciding what to modify.
