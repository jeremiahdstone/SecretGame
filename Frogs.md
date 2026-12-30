# Wandering frogs

SampleScene contains two small frogs and two large frogs under **Frog Habitat**.
Enter Play Mode to start their random hops and pauses.

Select **Frog Habitat** and edit **Size** to change the rectangular wandering area
in world units. Its selected gizmo shows the boundary. Move the habitat to move
the whole group. Keep its scale at (1, 1, 1) and its rotation at zero.

Reusable prefabs are in `Assets/Frogs/SmallFrog.prefab` and
`Assets/Frogs/LargeFrog.prefab`. Assign their **Wander Area** to the scene habitat.
Frogs without an assigned habitat, or outside their assigned habitat, wander
freely from their current position with no home radius or area boundary.
Inside their assigned habitat, frogs keep their hops within its boundary.

Players and enemies walk through frogs. Frogs keep solid, non-trigger colliders
and still stop at walls and other ground obstacles. Character/frog collision
pairs are ignored automatically, including after a carried frog is put down.

Press **Interact** (your configured binding) near a frog to put
it on your head. Each press picks up one frog, including frogs without a habitat.
Each additional frog's sprite bottom-center rests exactly on the preceding frog's
**anchorPoint** child. The bottom frog rests on the player's head support point.
Press **Drop** (your configured binding) to put down the bottom frog;
the remaining stack falls down into place. Holding either button does not repeat the action.
Pickup and drop checks respect solid walls. If no clear drop position is available,
the stack stays intact. Controls belong to each player's own paired devices.

Press **Interact** near a mailbox to deposit your whole stack. The frogs land
one at a time, and the mailbox bounces on each landing. Interacting with an empty
stack makes it bounce once. The mailbox takes priority over nearby pickup targets.
Each landing records the frog's variety and size in the current run.

The first mailbox landing of each variety/size also saves its discovery for the
hub collection. Pickup alone does not discover a toad. Existing saved discoveries
remain valid. New discoveries show the depositor a notification at the bottom left
of their camera viewport, with the **Success** sound. Notifications slide in from
the left, squash/stretch and wobble, stack upward, stay visible for 3.5 seconds,
then slide/fade away. Additional discoveries queue when the viewport is full.

**Assets/Resources/NewToadPopup.prefab** uses the UI authored in Hub (the Hub keeps
an inactive instance for editing). Its **New Toad Popup** component controls the
visible duration. **New Toad Notifications**, added to each level's camera rig,
controls scale, margins, spacing, and stagger time. The name uses "Toad" and its
rarity color: common `#c7dcd0`, uncommon `#91db69`, rare `#8fd3ff`, legendary `#fbb954`.
The icon uses the deposited toad's sprite and palette. **Tools > Frogs > Run New
Toad Popup Tests** runs the optional discovery/UI checks and mailbox regressions.

The hub's **GameMenu > Quota** setting defaults to **75%** and adjusts in five
percentage-point steps; **Off** disables the quota bonus and penalty. Each run
locks its quota after habitats assign frog species, using the actual sell value
of every active level frog, including its size. The target rounds down to whole
dollars below $20, $5 increments below $100, $10 increments below $500, and $50
increments below $1,000; larger values use larger decimal increments. Later
deposits or spawns do not change the target. The level money label shows
**earnings / quota**, shared by both players.

Meeting or exceeding quota adds **10%** to the run's earnings. Missing quota
subtracts **25%**, and running out of time subtracts another **25%**. Every
modifier uses the original deposited earnings: both failures pay 50%, and meeting
quota but timing out pays 85%. The final whole-dollar payout rounds down once;
existing banked money is not reduced. Frogs already thrown into a mailbox still
count when exiting or timing out, but their time bonus cannot reverse a timeout
that already triggered the return. `GameSession.LastRunResult` retains the frozen
earnings, quota, modifiers, timeout status, and final payout for the later results
popup. The popup itself is not implemented yet.

The player prefab's **Player Interaction Prompts** component shows `controller_ps_0`
above the nearest frog that player can pick up, and `controller_ps_218` above the
nearest enemy they can incapacitate. Enemy prompts require the same rear position,
facing, range, and clear path as the attack. Both icons can appear at once.
Prompts hide when targets become unavailable, input is inactive, or the player is
stunned. Icons use their authored sprite size at local scale (1, 1, 1) after the
popup animation. Pickup prompts follow the frog's head anchor and its hop, rather
than the full sprite rectangle. **Pickup Height Above Target** sets their gap
(0.0625 units by default); **Height Above Target** sets the enemy prompt gap above
its head anchor (also 0.0625). Both prompts pop to **Popup Peak Scale** (1.15), then
settle to scale 1 over **Popup Duration** (0.08 seconds).
These settings, **Pickup Icon**, and **Takedown Icon** can be changed on the player prefab. These temporary
PlayStation icons do not change bindings or switch automatically with devices.
Use **Tools > Top Down Player > Run Interaction Prompt Tests** to run just the two
prompt checks, rather than the full enemy suite.

Tune **Player Frog Carry** on the player prefab to change pickup radius, drop
distance, and **Head Anchor**. The player's **anchorPoint** child supports the
bottom frog; moving it adjusts the whole stack. **Head Offset** is used only when
no head anchor exists. Move each frog prefab's **anchorPoint** to adjust where
the next frog rests; sprite pivots and scaled frogs are accounted for automatically.
No extra stack gap is added. The shared player/enemy animator uses
**IsHoldingFrog** to select **IdleHoldingFrogs** or **WalkHoldingFrogs**. Their
independent directional blend trees currently use the ordinary idle and walking
clips as placeholders; replace those carrying-tree clips when the special art is
ready. Additional pickups and bottom drops keep the holding state active until
the stack is empty. Sprint still affects only the moving animation.

Pickup and drop use DOTween hop arcs and hold the frog's existing jumping frame
until landing. Remaining stacked frogs use a short settling tween after a bottom
drop. Targets follow a moving carrier, and the stack is updated bottom-to-top to
keep the sprite bottoms aligned with the authored anchors. **Frog Wander > Carry
Animation** exposes pickup duration, drop duration, settle duration, and hop height.
Physics stays suspended until a dropped frog lands; its usual physics and idle
animation then resume. Disabling or destroying a carrier cancels in-flight carry
motions and safely releases its frogs. Existing Interact/Drop bindings are preserved.

Stealth enemies can notice escaped frogs, carry them on their heads, and return
them to their assigned habitat. A frog without a **Wander Area** is left alone.
After a successful return, the enemy walks back to the pickup spot and scans for
**Frog Recheck Duration** seconds. If it notices another escaped frog, it repeats
the task; otherwise it resumes its normal job. The recheck timer starts on arrival.
Carrying temporarily suspends hopping and physics; putting the frog down restores
both. Interrupting or destroying the carrier releases the frog safely nearby.

On **Frog Wander**, tune **Hop Distance**, **Hop Duration**, **Idle Duration**, and
**Hop Height**. Each range chooses a new random value per hop/pause. Large frogs
default to longer, slower hops and longer rests than small frogs.

The ground Rigidbody2D and collider move on the XY plane. The **Visual** child
rises and falls during a hop; its Animator switches between your original idle
and jump clips using **IsHopping**. The jump state's **HopAnimationSpeed** keeps
the pose timed to the selected hop duration. Horizontal motion flips the sprite.

Solid Collider2D objects on **Obstacle Layers** block hops; triggers do not.
Frogs wait and try a new route when no hop is clear.

Use **Tools > Frogs > Create Frogs in Current Scene** for setup in another scene.
Use **Tools > Frogs > Configure Frog Interactions** to repair the player prefab
and animator carrying slots if needed; the supplied assets are already configured.
Existing generated prefabs and existing scene frogs keep their settings.
Use **Tools > Frogs > Run Frog Integration Test** to check both frog sizes,
obstacle blocking, player stacking, safe drops, and per-player input in Play Mode.
