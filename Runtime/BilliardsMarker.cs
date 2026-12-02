using StageTime.SDK;
using UnityEngine;

/// <summary>
/// The ball-in-hand marker (VRCBCE PoolPositioner), an <see cref="STPickup"/>: while it is held the cue ball follows it
/// (clamped to the table, and to the kitchen on the break), and dropping it places the cue ball. The table makes it
/// pickupable only for the player with ball in hand.
/// </summary>
public class BilliardsMarker : StageTimeBehaviour
{
    public BilliardsTable table;
    [Tooltip("This object's ST Pickup.")]
    public STPickup marker;

    public override void OnDrop()
    {
        // Only the player letting go places the ball: the table dropping or disabling the marker (the ball in hand
        // passing on), a theft or a respawn doesn't. Neither does a cancel on the player's side (the menu opening on
        // desktop, tracking lost in VR; reason Disabled): the marker stays on the ball, pickupable, to grab again.
        // _PlaceBall still checks the ball in hand is the local player's.
        if (marker.lastDropReason == STPickupDropReason.Player) table._PlaceBall();
    }
}
