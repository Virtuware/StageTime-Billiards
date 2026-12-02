using StageTime.SDK;
using UnityEngine;

/// <summary>
/// The cue's second grip, held by a VR player's other hand (VRCBCE PoolOtherHand). The cue (<see cref="BilliardsCue"/>)
/// points from its main grip towards this grip. Pressing the trigger while holding it locks the point the cue aims
/// through, like a bridge hand on the cloth, until it is released or dropped.
/// VRCBCE moved the grip back to the lock point every frame and reparented it to leave the main grip while held;
/// StageTime moves a held pickup with the hand and unparents it itself, so the lock is a synced point instead (every
/// player's cue aims through it) and the grip stays in the hand. The lock counts only while someone holds the grip, so
/// a holder who leaves, or whose grip is taken, can't leave it behind.
/// </summary>
public class BilliardsCueOffhand : StageTimeBehaviour
{
    [Tooltip("The space the lock point is stored in (Core Table Code), so it stays put when the table moves.")]
    public Transform space;
    [Tooltip("This grip's ST Pickup.")]
    public STPickup pickup;

    // Written by the holder, who owns this grip once they pick it up (2 + 3 words).
    [Synced] private bool isLocked;
    [Synced] private Vector3 lockLocation;

    private bool heldLocally;

    /// <summary>Where the cue aims through: the lock point while the holder keeps the trigger down, else this grip.</summary>
    public Vector3 TargetPosition =>
        isLocked && space != null && pickup != null && pickup.IsHeld ? space.TransformPoint(lockLocation) : transform.position;

    /// <summary>Clears the lock (the main grip's new holder calls it after taking this grip).</summary>
    public void _ClearLock()
    {
        isLocked = false;
    }

    public override void OnPickup()
    {
        heldLocally = true;
        isLocked = false; // taken from another hand: their lock isn't ours
    }

    public override void OnPickupUseDown()
    {
        lockLocation = space != null ? space.InverseTransformPoint(transform.position) : transform.position;
        isLocked = true;
    }

    public override void OnPickupUseUp()
    {
        isLocked = false;
    }

    public override void OnDrop()
    {
        heldLocally = false;
        isLocked = false;
    }

    public override void OnOwnershipTransferred(StageTimePlayer player)
    {
        // This client now owns the grip without holding it (the master reclaimed it from a holder who left): clear the
        // lock it inherited. A holder's own lock stays (the ownership can arrive after the trigger was pressed).
        if (player != null && player.isLocal && !heldLocally) isLocked = false;
    }
}
