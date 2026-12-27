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
  Failed or stalled waypoints enter a temporary blacklist for **Blocked Waypoint
  Retry Delay** (8 seconds), including during return-to-patrol selection. Other
  points remain eligible. If all are blocked, the enemy looks around while waiting
  to retry. Moving a blocked waypoint immediately clears its cooldown.
- **Vision Range** and **Vision Angle** define the cone. Vision follows the same
  strictly left/right/up/down direction as the animator, even during diagonal
  movement. Select the enemy to see its cone and patrol route in the Scene view.
- **Near Detection Time** and **Far Detection Time** set how long full detection
  takes (0.15 seconds nearby, 1 second at maximum range). Detection time increases
  linearly with distance. Partial suspicion falls
  by **Suspicion Decay** per second when sight is lost. Suspicion must reach 100%
  before chasing starts; it is shown live in the Inspector in Play Mode.
- At **Suspicious Threshold** (30%), the enemy pauses for **Suspicious Pause
  Duration** (0.4 seconds), turns toward its last sighting, and shows a question
  reaction. It then approaches cautiously at **Suspicious Move Speed** (1.2),
  stopping at **Suspicious Stop Distance** (0.8). Losing sight freezes the target
  position. On arriving or abandoning a blocked approach, it looks around for
  **Suspicious Look Duration** (1.5 seconds), then resumes its routine. **Suspicious
  Travel Timeout** (4 seconds) limits the approach. Full detection interrupts this
  stage and starts pursuit; suspicion alone cannot trigger a dive.
- Each enemy automatically shows a small **Detection Bar** above its head while
  it has any detection progress. It fills from yellow to red, reaching full at
  detection. The bar remains visible while awareness fades out of sight, then
  hides when empty or incapacitated. **Show Detection Bar**, **Detection Bar
  Offset**, **Detection Bar Size**, and its colors tune the display. Existing
  scene enemies receive the display at runtime without prefab or Canvas setup.
  The outline is one full sprite pixel thick. Bar dimensions round to whole
  sprite pixels, with a minimum height of four pixels to keep the fill readable.
- Losing sight gradually reduces detection at **Suspicion Decay** per second,
  including after full detection and during chase grace, dives, searching, and
  returning. Entering search or resuming a routine does not reset the level.
  Seeing the same player again builds from the remaining amount; a player still
  being actively chased restores full detection when seen. Each enemy has its
  own meter. At the default decay of 0.5, a full meter takes two seconds to empty.
- **Vision Blocking Layers** selects solid colliders that obstruct sight.
  Trigger volumes, the enemy's own collider, and the player's colliders do not
  obstruct sight. The player's transform is the point tested for visibility.
- **Player Target** can identify a specific player. Leave it empty to discover
  joined local players automatically, including players who join later. Each
  enemy builds suspicion of one player at a time.
- Interact near a bush to hop inside; interact again to hop onto clear ground
  beside it. Bushes squash and stretch on entry and exit. Hidden players and
  their carried frogs are invisible, cannot move or attack, and cannot be seen
  by enemies. A guard already pursuing that player must clearly watch the entry
  to remember the hiding place. **Bush Entry Confirmation Time** (0.15 seconds)
  requires a clear stretch of the hop; a confirmed sighting stays remembered if
  the player slips out of view before landing. The guard can begin observing
  after the first frame of entry. **Bush Entry Witness Angle** and
  **Bush Entry Witness Range** default to zero, using the guard's current alerted
  forward vision. Positive values optionally narrow that cone or shorten its range.
  The normal 360-degree pursuit perception does not reveal bush entry, and
  entrances blocked throughout the hop stay hidden.
  Confirmed witnesses approach in **InvestigatingBush** state and force that
  particular player to hop out after **Bush Force Out Delay** (0.5 seconds)
  within reach. Exiting immediately restores full aggression for that guard,
  including during the hop. Guards without a confirmed entry lose sight normally,
  and shared bushes do not reveal or eject other occupants.
  **Bush Investigation Distance** (1.2 units) sets how close guards approach.
  Frog retrieval still takes priority; guards resume the bush investigation
  afterward if the witnessed player is still inside.
  **Can Share** on **Bush Hideout** defaults
  to true; turn it off to allow one player per bush, including during entry.
  **Interaction Range**, **Hiding Offset**, **Exit Distance**, **Hop Duration**, and
  **Hop Height** tune the interaction. Blocked exits keep the player safely inside
  until another exit attempt. Holding **Move** while exiting chooses the hop
  direction, using the player's existing bindings and movement deadzone. With
  no directional input, a forced hop favors moving away from the guard; a voluntary
  hop favors the side the player entered from. If the
  preferred landing is blocked, nearby safe directions are checked instead.
  Procedural levels scatter bushes near paths using
  **Bush Chance** (2.5% of prop sites before placement checks), **Bush Spacing**
  (7 units), and **Bush Clearing Radius** (1.5 units) on **Procedural Level**.
- **Patrol Speed**, **Chase Speed**, and **Chase Stop Distance** control movement.
  Chasing accelerates the shared walking animation. Enemies update their knowledge
  of the player's position, last observed movement direction, and sighting time
  only when they can actually see the player. Breaking sight freezes this evidence.

Nearby guards cooperate through **Teamwork** settings. A pursuing enemy shares
the player's identity, last observed position, and observed escape direction at
**Team Alert Repeat Interval** (0.5 seconds), while its sighting is still recent.
Within **Team Alert Range** (5 units), an ally must see the pursuing enemy or hear
its call within **Team Call Range** (2.5 units). Solid walls block communication.
Incapacitated enemies and enemies already pursuing a player ignore reports.

A guard already suspicious of that same player gets **Team Recognition Time**
(0.2 seconds) assistance while seeing the player itself. It must finish its own
recognition before chasing, and its usual pursuit delay still applies before a
dive. Calm guards become alerted and turn toward the report. An ally unable to
see the player investigates the reported position at search speed, then searches
for **Team Investigation Duration** (4 seconds). Reports do not change the ally's
own last-seen evidence or track hidden movement. Different players' meters do
not combine, and guards with their own visible suspect keep their current focus.

**Team Alert Memory** (5 seconds) limits the recognition assistance. Repeated
reports of the same position do not restart an investigation; a movement of
**Team Report Refresh Distance** (0.75 units) warrants a new destination. Only
enemies with their own recently observed pursuit can broadcast, so an unseen
player report cannot cascade into a chain of automatic chases. **Enable Teamwork**
can disable communication per enemy.

After detection, the enemy follows this sequence:

1. **Chasing:** pursue the visible player. A known target remains visible behind
   the pursuing enemy when within range and unobstructed, including during dives
   and recovery. Unaware guards retain their rear blind spot. Players hidden
   inside bushes remain concealed, including from pursuing enemies.
   **Lost Sight Grace Period** (4 seconds) keeps pursuit active after losing sight.
   **Pursuit Look Ahead Distance** (1.5 units) carries the chase past the last
   sighting along the player's last observed movement, stopping the prediction at
   walls. The enemy closes to **Arrival Distance** and scans on arrival instead
   of stopping short at **Chase Stop Distance**. Seeing the player again resets
   the grace period. Hidden movement is never tracked.
2. **Searching, approaching:** path to the last known position, using **Search Speed**.
   The search countdown has not started yet. **Investigation Timeout** (20 seconds)
   limits attempts to reach an inaccessible or blocked last known position.
3. **Searching, sweeping:** on arrival, start **Search Duration** (12 seconds), pause
   to look around, then visit up to **Search Point Count** (4) distinct reachable
   destinations within **Search Radius** (3 units). The planner scores reachable
   corners, junctions, dead ends, and locations behind cover. Its first destination
   strongly favors the last observed movement direction, then spreads subsequent
   checks across different locations. **Checked Search Memory** (20 seconds)
   prevents repeated checks of recently inspected, mutually visible locations,
   including across searches. Positions hidden behind a wall from a checked
   location remain eligible. Timed-out destinations are not marked inspected.
   Each **Search Point Pause** rotates the gaze in cardinal steps at **Scan Turn
   Interval**. **Search Point Travel Timeout** skips a destination that becomes
   blocked. If there are no suitable points, the enemy scans in place for the
   remaining search time. A lost or disabled player still leaves remembered evidence.
4. **Returning:** after searching unsuccessfully, return to the guard post or resume
   at the current patrol waypoint. Enemies can reacquire the player during this trip.
5. **Guarding/patrolling, alerted:** keep heightened perception for **Alert Cooldown**
   (15 seconds) after returning, then restore normal detection settings.

While chasing a visible player within **Dive Range** (2.5 units), an enemy commits
to a straight dive toward the player's position at launch. Players can dodge;
the dive does not steer. Set Dive Range to zero to disable attacks. **Dive Speed**
defaults to 6 units/second. Solid obstacles stop both the dive and its slide.
**Dive Pursuit Delay** (0.35 seconds) requires an established chase before diving;
being nearby, suspicious, or generally alerted is insufficient. The pursuit timer
resets whenever chasing ends, including searching, incapacitation, or disabling
the enemy. Even a zero delay requires entering pursuit before attempting a dive.
A successful tackle stops at the first player's contact point, including at high
dive speeds. The enemy finishes its landing and recovery in place instead of
passing through the player or sliding into players behind them. Missed dives
retain their normal landing slide.

The shared animator includes `EnemyDiveForward` (down), `EnemyDiveRight`,
`EnemyDiveBack` (up), and `EnemyDiveLeft`. The AI samples the six frames at the
clip's authored frame rate. The final faceplant starts a decelerating slide using
**Dive Slide Speed** (3) and **Dive Slide Duration** (0.3 seconds), then holds that
sprite while stationary for **Dive Recovery Duration** (0.8 seconds). Dive states
have zero animator playback speed because the AI advances their time directly.
On getting up, the enemy resumes pursuit with a fresh lost-sight grace period,
so time spent committed to the dive does not consume the chance to chase again.
A missing or disabled target starts a search at its last known position.
**Dive Cooldown** (1.5 seconds) limits how
soon it can dive again after recovering. Incapacitation interrupts the attack.

Contact during the dive or slide knocks the top half of the hit player's frog
stack onto available nearby ground, rounding the loss up for odd counts (five
frogs becomes two; one becomes zero). A tackle hits its first victim once.
Frog drops preserve the surviving stack, avoid walls and other drop landings,
and use the existing drop animation and restored ground physics. Stationary
recovery does not hit players. Input bindings are unaffected.

On **GameSession**, **Tackle Time Penalty** removes 5 seconds per tackle from a
timed run and displays a signed negative popup beside the timer, using the same
feedback as frog time bonuses. Set it to zero to disable. Empty-stack tackles
still count; untimed runs receive no time penalty. The timer clamps at zero and
the existing timeout flow ends the run. Each connected tackle increments
`RunData.timesCaught` once.

A dive hit also jolts the player in the impact direction, even with an empty frog
stack. On the player's **Movement** component, **Hit Reaction > Hit Jolt Speed**
(4.5) and **Hit Jolt Duration** (0.18 seconds) tune the shove. Rigidbody2D collisions
stop it at walls. **Hit Stun Duration** (1 second) independently blocks movement,
sprinting, attacks, pickup, and drop after impact. The initial shove slows to a
stop, then the player remains stationary for the rest of the stun. A hit cancels
the current takedown. Control returns to the player's existing actions afterward.
Disabling Movement clears the reaction.

The same hit uses DOTween **DOPunchRotation** to wobble the player sprite and
remaining frog stack from side to side. **Hit Wobble Duration** (0.75 seconds),
**Hit Wobble Degrees** (8), and **Hit Wobble Vibrato** (4) on Movement tune the
effect. The head support follows the tilted player, and each carried frog leans
with it. The player's collider follows its normal knockback path. Dropped frogs
return to their original rotation. Repeated hits restart the wobble; completion
or disabling Movement restores the original rendering and stack orientation.

Players can keep moving and sprinting during their own attacks. Pressing their
existing **Attack** action again while an attack is active immediately restarts
the animation and hit-delay timer, even during attack cooldown. The interrupted
swing's pending hit is cancelled; each restarted swing applies at most one hit.
Holding the action does not repeatedly restart it. **Attack Cooldown** still
applies when starting an attack after the previous swing has finished.

Players cannot take down the enemy pursuing them, including during the lost-sight
grace period, dives, sliding, and dive recovery. A different player can sneak up
behind that enemy and incapacitate it. The takedown prompt follows the same rule,
and the attack checks the pursued player's identity again when the swing lands
and during range grace. Rear position, range, and wall checks apply to both
unaware and pursuing enemies. Player facing is ignored:
being anywhere in the rear half of the guard is sufficient with the default
**Takedown Rear Angle** of 180 degrees. On **Movement**, **Takedown Range Grace
Period** (0.3 seconds) keeps a recently in-range enemy eligible within **Takedown
Grace Distance** (0.5 extra units). Grace applies during attack wind-up and to
the prompt. It never bypasses walls, rear position, or the restriction on the
player being pursued.

While chasing, searching, returning, or cooling down, **Alerted Vision Angle**
(150 degrees) and **Alerted Vision Range Multiplier** (1.2) widen perception.
**Alerted Detection Time** (0.3 seconds) gives faster recognition during searches
and returns. Solid walls still block sight, and all gaze directions remain strictly
left/right/up/down. Reacquiring a visible player starts a fresh chase and search cycle.

The live Inspector shows the current state, search phase, remaining search time,
and alert cooldown. Scene gizmos show the effective vision cone, remembered player
position, search radius, and candidate destinations. The old **Tracking Memory
Duration** setting has been replaced by these grace, search, and alert settings.

Additional states handle other tasks:

- **InvestigatingSound:** a future sound/propagation system calls
  `enemy.HearSound(worldPosition)` after deciding the guard can hear it. The guard
  paths to that position, looks around for **Sound Look Duration**, then resumes
  its routine. The hook returns whether the sound was accepted. It can redirect
  a search or return, but cannot interrupt chasing, frog retrieval, or incapacitation.
  It does not play audio or model hearing range/occlusion itself. Seeing a player
  during investigation can still build suspicion and start a chase.
- **RetrievingFrog:** guards notice visible frogs outside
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
  default shocked pause is 0.2 seconds. **IdleHoldingFrogs** and **WalkHoldingFrogs**
  in the shared animator provide carrying slots with regular animation placeholders.
  **Frog Chase Speed**, **Frog Carry Speed**, **Frog Pickup Distance**, and
  **Frog Task Timeout** tune the task. Unreachable habitats are retried until the
  timeout, then the frog is put down nearby; it is never teleported home.
- **AggroRetrievingFrog:** while pursuing a player, a guard prioritizes visible
  frogs recently dropped by that player, including frogs knocked loose by a
  tackle. **Aggro Frog Drop Memory** (5 seconds) defines a recent drop. This mode
  skips the casual notice pause, grabs the frog at **Aggro Frog Pickup Speed**
  (4.5), and rushes it home at **Aggro Frog Return Speed** (4). Carry animations
  speed up with movement. These settings are separate from casual retrieval.
  The guard remembers the player and updates their last seen position only while
  they remain visible. On returning the frog it immediately resumes chasing a
  visible player, or searches their last observed position. It skips the casual
  trip back to the pickup spot and recheck pause. If a player grabs the ground
  frog first, or the task times out, the guard likewise resumes its pursuit or
  search. Ordinary frogs found during a chase are still retrieved casually,
  but do not erase that chase either. The pursued player cannot incapacitate a
  guard during this detour; another player can still sneak up behind it.
- **Incapacitated:** call `enemy.Incapacitate()` for **Incapacitation Duration**
  (60 seconds), or `enemy.Incapacitate(seconds)` for a custom duration. This can
  interrupt every other state. The guard stops perceiving and moving, freezes
  its Rigidbody2D and animator, and dims its sprite. Repeated hits can extend
  the remaining time. On recovery, physics, sprite color, and animation are
  restored, then the guard searches its immediate surroundings using **Recovery
  Search Duration** (8 seconds) and **Recovery Search Radius** (2 units). It then
  returns to work. This uses the existing sprite and animations; a dedicated
  knockout/get-up clip is not required.

Visible escaped frogs take priority over players, sound, and ally rescue, even
during a chase. A committed dive, slide, and recovery finish before the guard
can retrieve a dropped frog, giving players a chance to recover it. Once a frog
task starts, player detection and team reports cannot interrupt it. Incapacitation
takes priority over all tasks. Interrupting a frog task releases its reservation and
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

Guards collide with one another, including during dives, while players retain
their pass-through interaction with enemies. **Enemy Separation Distance** (0.3)
and **Enemy Avoidance Strength** (1.5) tune how early guards steer around nearby
guards. Sweeps reserve clearance for both guards' movement in the same physics
tick, preventing kinematic enemies from entering one another.

After creating enemies and their patrol points, use **Tools > Stealth Enemies >
Configure 2D Navigation**, then save the scene. This command upgrades existing
enemy prefabs with a Seeker, adds missing Seekers to scene enemies, and creates
or reuses an A* Grid Graph named **Stealth Enemy Navigation**. It configures:

- An XY grid with 0.25-unit nodes, eight connections, and corner
  cutting disabled.
- Navigation code in the existing enemy script checks enemy collider footprints
  against the **Obstacle** layer, with height testing off. It hooks into scans and
  graph updates automatically; no additional component or script import is needed.
- Clearance uses the actual collider bounds, offset, and obstacle padding. Node
  connections are swept for clearance instead of inflating a large circle around
  every node. Narrow corridors that fit the enemy can remain walkable.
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

**Destination Snap Distance** (0.75 units) allows a waypoint or remembered search
position slightly outside the walkable grid to finish at its nearby valid path
endpoint. Arrival uses that endpoint; the original waypoint and player evidence
remain unchanged. Larger projections and disconnected routes are rejected.
**Navigation Stall Timeout** (2 seconds) detects a destination where the enemy
stops moving. Patrollers skip that waypoint and try the next one, including when
returning after a chase. Stalled search destinations are abandoned rather than
holding up the enemy. Guards unable to return look around and retry. If every
patrol point is unreachable, the enemy looks around while retrying selection;
it never bypasses wall collisions. Place waypoints on the walkable graph and
rescan after changing obstacles to make all routes available again.

Use **Tools > Stealth Enemies > Run AI Integration Tests** to check suspicion,
distance, sight blocking, cardinal vision, patrols, search timing and destinations,
alerted recognition, cooldown, collisions, wall detours, unreachable destinations,
sound investigation, frog retrieval and interruptions, incapacitation/recovery,
and shared animator configuration. The existing runner writes results under
`Logs/TopDownMovementTests.xml` and `Logs/TopDownMovementTestDetails.txt`.
