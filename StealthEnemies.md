# Stealth enemies

Use **Tools > Stealth Enemies > Create Guard** or **Create Patroller** to add an
enemy to the current scene. Both use `Assets/Enemies/StealthEnemy.prefab`, which
shares the player's `TopDownPlayer.controller` and animations. Enemies have no
player input component. Their red sprite tint distinguishes them from players.

Select an enemy and tune **Stealth Enemy AI** in the Inspector:

- **Routine** selects guarding or patrolling. Guards remember their starting
  position and face **Guard Direction** when standing at their post.
- **Patrol Points** are visited in order, looping with **Waypoint Pause** at each
  point. The patroller creation command supplies four movable scene waypoints.
  Keep waypoint objects outside the moving enemy's hierarchy.
- **Vision Range** and **Vision Angle** define the cone. Vision follows the same
  strictly left/right/up/down direction as the animator, even during diagonal
  movement. Select the enemy to see its cone and patrol route in the Scene view.
- **Near Detection Time** and **Far Detection Time** set how long full detection
  takes. Detection time increases linearly with distance. Partial suspicion falls
  by **Suspicion Decay** per second when sight is lost. Suspicion must reach 100%
  before chasing starts; it is shown live in the Inspector in Play Mode.
- **Vision Blocking Layers** selects solid colliders that obstruct sight.
  Trigger volumes, the enemy's own collider, and the player's colliders do not
  obstruct sight. The player's transform is the point tested for visibility.
- **Player Target** can identify a specific player. Leave it empty to discover
  joined local players automatically, including players who join later. Each
  enemy builds suspicion of one player at a time.
- **Patrol Speed**, **Chase Speed**, and **Chase Stop Distance** control movement.
  Chasing accelerates the shared walking animation. Enemies update their knowledge
  of the player's position, last observed movement direction, and sighting time
  only when they can actually see the player. Breaking sight freezes this evidence.

After detection, the enemy follows this sequence:

1. **Chasing:** pursue the visible player. **Lost Sight Grace Period** (0.4 seconds)
   tolerates brief interruptions while continuing toward the last observed position.
   Seeing the player again resets the grace period. Hidden movement is never tracked.
2. **Searching, approaching:** path to the last known position, using **Search Speed**.
   The search countdown has not started yet. **Investigation Timeout** (20 seconds)
   limits attempts to reach an inaccessible or blocked last known position.
3. **Searching, sweeping:** on arrival, start **Search Duration** (12 seconds), pause
   to look around, then visit up to **Search Point Count** (4) distinct reachable
   destinations within **Search Radius** (3 units). The first destination favours
   the last observed movement direction. Remaining locations fan out from there.
   Each **Search Point Pause** rotates the gaze in cardinal steps at **Scan Turn
   Interval**. **Search Point Travel Timeout** skips a destination that becomes
   blocked. If there are no suitable points, the enemy scans in place for the
   remaining search time. A lost or disabled player still leaves remembered evidence.
4. **Returning:** after searching unsuccessfully, return to the guard post or resume
   at the current patrol waypoint. Enemies can reacquire the player during this trip.
5. **Guarding/patrolling, alerted:** keep heightened perception for **Alert Cooldown**
   (15 seconds) after returning, then restore normal detection settings.

While chasing, searching, returning, or cooling down, **Alerted Vision Angle**
(150 degrees) and **Alerted Vision Range Multiplier** (1.2) widen perception.
**Alerted Detection Time** (0.3 seconds) gives faster recognition during searches
and returns. Solid walls still block sight, and all gaze directions remain strictly
left/right/up/down. Reacquiring a visible player starts a fresh chase and search cycle.

The live Inspector shows the current state, search phase, remaining search time,
and alert cooldown. Scene gizmos show the effective vision cone, remembered player
position, search radius, and candidate destinations. The old **Tracking Memory
Duration** setting has been replaced by these grace, search, and alert settings.

Three additional states handle other tasks:

- **InvestigatingSound:** a future sound/propagation system calls
  `enemy.HearSound(worldPosition)` after deciding the guard can hear it. The guard
  paths to that position, looks around for **Sound Look Duration**, then resumes
  its routine. The hook returns whether the sound was accepted. It can redirect
  a search, return, or frog task, but cannot interrupt chasing or incapacitation.
  It does not play audio or model hearing range/occlusion itself. Seeing a player
  during investigation can still build suspicion and start a chase.
- **RetrievingFrog:** calm guards and patrollers notice visible frogs outside
  their assigned **Wander Area**. They pause for **Frog Shock Duration**, display
  an exclamation mark, then pursue the frog. A frog with no assigned area, one
  already inside its area, or one obscured by a wall does not trigger the task.
  Only one guard may reserve a frog. Players can grab a ground frog before the
  guard reaches it; this cancels the guard's reservation. Already carried frogs
  cannot be taken by another carrier. If the frog returns by itself, the task ends.
  On pickup the frog stops hopping and its physics simulation is suspended. It
  follows **Frog Carry Point** on the guard's head; when unassigned, a runtime
  carry point uses **Frog Carry Offset**. The guard finds a reachable position
  in the frog's own habitat and puts it down with clearance from obstacles and
  the guard. Normal frog physics, sprite sorting, and wandering resume afterward.
  The guard then walks back to the pickup location and scans in cardinal directions
  for **Frog Recheck Duration** (3 seconds, starting on arrival). Another visible
  escaped frog starts a new retrieval; otherwise the guard resumes its job. The
  default shocked pause is 1 second. **IdleHoldingFrogs** and **WalkHoldingFrogs**
  in the shared animator provide carrying slots with regular animation placeholders.
  **Frog Chase Speed**, **Frog Carry Speed**, **Frog Pickup Distance**, and
  **Frog Task Timeout** tune the task. Unreachable habitats are retried until the
  timeout, then the frog is put down nearby; it is never teleported home.
- **Incapacitated:** call `enemy.Incapacitate()` for **Incapacitation Duration**
  (60 seconds), or `enemy.Incapacitate(seconds)` for a custom duration. This can
  interrupt every other state. The guard stops perceiving and moving, freezes
  its Rigidbody2D and animator, and dims its sprite. Repeated hits can extend
  the remaining time. On recovery, physics, sprite color, and animation are
  restored, then the guard searches its immediate surroundings using **Recovery
  Search Duration** (8 seconds) and **Recovery Search Radius** (2 units). It then
  returns to work. This uses the existing sprite and animations; a dedicated
  knockout/get-up clip is not required.

Player detection takes priority over sound and frog tasks. Incapacitation takes
priority over all tasks. Interrupting a frog task releases its reservation and
puts down any carried frog with its normal physics restored. Destroying or
disabling the carrier also releases the frog; frogs are never parented under
the carrier and therefore survive its destruction. Disabling an incapacitated
guard restores its frozen components and cancels the down state.

Movement uses A* Pathfinding Project's **Seeker** to route patrols, chases, searches,
and returns around obstacles, while Rigidbody2D moves on the XY plane.
Characters pass through frog colliders. Frogs still collide with walls, while
character movement sweeps explicitly skip frogs. The collider is swept against
**Obstacle Layers** to stop at solid objects
between graph updates. Facing and vision follow the current route segment and
stay strictly cardinal. Do not add AIPath or AILerp: this component owns movement.

After creating enemies and their patrol points, use **Tools > Stealth Enemies >
Configure 2D Navigation**, then save the scene. This command upgrades existing
enemy prefabs with a Seeker, adds missing Seekers to scene enemies, and creates
or reuses an A* Grid Graph named **Stealth Enemy Navigation**. It configures:

- An XY grid with 0.25-unit nodes, eight connections, and corner cutting disabled.
- 2D collision testing against the **Obstacle** layer, with height testing off.
- Collision clearance based on enemy colliders plus padding and a grid margin.
- Bounds covering the camera, obstacles, enemies, patrol points, and frog habitats, with extra
  room around the edges. Expand the grid manually for larger playable spaces.
- Scanning on startup so the scene's current Obstacle colliders are included.

Put walls on the **Obstacle** layer and give them non-trigger **Collider2D**
components. Keep enemies and players on their own layers, outside Obstacle.
Re-run the configuration command after changing patrol bounds or enemy sizes.
Scan the graph again after editing obstacles. For moving or newly spawned walls
in Play Mode, update their old and new bounds using
`AstarPath.active.UpdateGraphs(bounds)`; replanning alone does not update a graph.

**Repath Interval** controls how often routes are recalculated (default 0.25
seconds). **Destination Change Distance** requests a new route immediately when
the destination moves significantly. **Path Waypoint Distance** controls corner
arrival precision. Enemies wait while their first path is calculated or when no
valid route exists; they do not fall back to walking straight through obstacles.
During searches, routes follow remembered evidence and sampled reachable points.
The hidden player's current transform never supplies a navigation destination.

Use **Tools > Stealth Enemies > Run AI Integration Tests** to check suspicion,
distance, sight blocking, cardinal vision, patrols, search timing and destinations,
alerted recognition, cooldown, collisions, wall detours, unreachable destinations,
sound investigation, frog retrieval and interruptions, incapacitation/recovery,
and shared animator configuration. The existing runner writes results under
`Logs/TopDownMovementTests.xml` and `Logs/TopDownMovementTestDetails.txt`.
