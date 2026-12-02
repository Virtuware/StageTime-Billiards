using StageTime.SDK;
using UnityEngine;

/// <summary>
/// One pool cue (VRCBCE PoolCue), on the cue's main grip, an <see cref="STPickup"/> at the butt of the cue. The cue
/// itself (<see cref="cueParent"/>, with its mesh and tip) is not a pickup: every player computes it from the two
/// grips' synced poses, so remote players see it too. It sits on the main grip and points at the other-hand grip
/// (<see cref="otherHand"/>); in VR the other hand holds that grip, so the cue is held two-handed. VR players press the
/// main hand's trigger to arm a shot: the cue then slides only along the line it had, and the table strikes the cue
/// ball when the tip sweeps through it. Desktop and phone players aim in the table's desktop view instead
/// (<see cref="BilliardsDesktopView"/>), which moves the cue while it is open.
/// Only the players of the cue's team may hold it, both cues in practice (VRCBCE GrantCueAccess); taking the grip
/// takes its ownership, and the shooter takes the table's ownership when they strike.
/// </summary>
public class BilliardsCue : StageTimeBehaviour
{
    public BilliardsTable table;
    [Tooltip("0 = team 1's cue, 1 = team 2's cue.")]
    public int team;
    public BilliardsCueOffhand otherHand;
    [Tooltip("The cue mesh's parent, moved by this script (VRCBCE cueParent).")]
    public Transform cueParent;
    [Tooltip("This grip's ST Pickup.")]
    public STPickup pickup;
    [Tooltip("The other-hand grip's ST Pickup.")]
    public STPickup otherPickup;
    public MeshRenderer gripRenderer;
    public MeshRenderer otherGripRenderer;
    [Tooltip("The use prompt while a desktop or phone player holds the cue near the table.")]
    public string desktopUseText = "Aim shot";
    [Tooltip("The use prompt in VR (the trigger arms the shot).")]
    public string vrUseText = "Arm shot";

    private const float LerpSpeed = 16.0f;

    private readonly Quaternion upwardsRotation = Quaternion.Euler(-90, 0, 0);
    private Transform targetTransform;
    private Vector3 oldTargetPos;
    private Vector3 restGripPos;
    private Vector3 positionAtStartOfArming;
    private Vector3 normalizedLineOfCueWhenArmed;
    private bool isArmed;
    private bool isInVR;
    private bool heldLocally;
    private bool accessAllowed;
    private int respawnSerial;
    private bool respawnPending; // the grips still have to go back (see TryRespawn)
    private bool startupCompleted;

    private void Start()
    {
        targetTransform = otherHand.transform;
        ReadVR();

        // VRCBCE _Respawn(true): nobody may hold a cue until a game grants access.
        accessAllowed = false;
        pickup.pickupable = false;
        pickup.UseText = isInVR ? vrUseText : "";
        ResetTarget();
        PlaceAtRest(otherHand.TargetPosition);
        respawnSerial = table.CueState >> BilliardsTable.CueStateSerialShift;
        startupCompleted = true;
    }

    private void LateUpdate()
    {
        if (!startupCompleted) return;

        int state = table.CueState; // everything the cue reads from the table, in one call a frame
        UpdateAccess(state);

        // The other grip's TargetPosition is its own position unless it is held with the bridge lock on; reading the
        // transform directly avoids a call into the other script every frame (M7).
        Vector3 target = otherPickup.IsHeld ? otherHand.TargetPosition : targetTransform.position;

        // VRCBCE froze the cues while no game runs: they lie on their grips (also after a respawn). Written only when
        // a grip moved, not every frame.
        if ((state & BilliardsTable.CueStateTableActive) == 0)
        {
            if (transform.position != restGripPos || target != oldTargetPos) PlaceAtRest(target);
            return;
        }

        // The game moves the cue: lay it down again when the table goes back to its menus.
        restGripPos = Vector3.positiveInfinity;

        // The desktop view puts the cues in place while it is open.
        if ((state & BilliardsTable.CueStateInDesktopView) != 0) return;

        StageTimePlayer holder = heldLocally ? Networking.LocalPlayer : pickup.currentPlayer;
        if (isArmed)
        {
            // Pull the cue back or forth along the line it had when armed, by how far the grip moved along it.
            Vector3 offsetBetweenArmedPositions = transform.position - positionAtStartOfArming;
            cueParent.position = positionAtStartOfArming +
                                 normalizedLineOfCueWhenArmed * Vector3.Dot(offsetBetweenArmedPositions, normalizedLineOfCueWhenArmed);
        }
        else if (holder != null)
        {
            float lerpPercent = Time.deltaTime * LerpSpeed;
            cueParent.position = Vector3.Lerp(cueParent.position, transform.position, lerpPercent);
            bool holderInVR = heldLocally ? isInVR : holder.IsUserInVR();
            if (holderInVR) cueParent.LookAt(Vector3.Lerp(oldTargetPos, target, lerpPercent));
            else cueParent.rotation = upwardsRotation; // a desktop holder carries the cue upright
        }
        else
        {
            cueParent.position = transform.position;
            cueParent.LookAt(target);
        }

        oldTargetPos = target;
    }

    /// <summary>The cue lies on its main grip, pointing at the other grip.</summary>
    private void PlaceAtRest(Vector3 target)
    {
        restGripPos = transform.position;
        cueParent.position = restGripPos;
        cueParent.LookAt(target);
        oldTargetPos = target;
    }

    /// <summary>VRCBCE _AllowAccess / _DenyAccess and _Respawn, read from the table's <see cref="BilliardsTable.CueState"/>.</summary>
    private void UpdateAccess(int state)
    {
        bool allowed = (state & (team == 0 ? BilliardsTable.CueStateAccessTeam1 : BilliardsTable.CueStateAccessTeam2)) != 0;
        if (allowed != accessAllowed)
        {
            accessAllowed = allowed;
            pickup.pickupable = allowed;
            if (!allowed)
            {
                // Force the holder to let go (a pickup that stops being pickupable is also dropped by StageTime).
                otherPickup.pickupable = false;
                pickup.Drop();
                otherPickup.Drop();
            }
        }

        int serial = state >> BilliardsTable.CueStateSerialShift;
        if (serial != respawnSerial)
        {
            respawnSerial = serial;
            respawnPending = true;
            ResetTarget();
        }
        if (respawnPending) TryRespawn();

        // The use button's prompt (VRCBCE's "Start playing: E" screen prompt) shows while the desktop view can open.
        if (heldLocally && !isInVR)
        {
            bool canOpen = (state & BilliardsTable.CueStateCanEnterDesktopView) != 0 && (state & BilliardsTable.CueStateInDesktopView) == 0;
            string text = canOpen ? desktopUseText : "";
            if (pickup.UseText != text) pickup.UseText = text;
        }
    }

    /// <summary>
    /// Puts both grips back where they started, for everyone (VRCBCE _Respawn). Each grip's owner sends it. The master
    /// takes a grip whose owner left (or isn't known yet) and sends it once the ownership arrives; until a grip is
    /// handled the respawn stays pending, so it isn't lost.
    /// </summary>
    private void TryRespawn()
    {
        bool mainDone = TryRespawnGrip(pickup);
        bool otherDone = TryRespawnGrip(otherPickup);
        if (mainDone && otherDone) respawnPending = false;
    }

    private bool TryRespawnGrip(STPickup grip)
    {
        GameObject go = grip.gameObject;
        if (Networking.IsOwner(go))
        {
            grip.Respawn();
            return true;
        }
        StageTimePlayer owner = Networking.GetOwner(go);
        if (owner != null && owner.IsValid()) return true; // the owner respawns it on their device
        if (!Networking.IsMaster) return true;             // the master takes it
        Networking.SetOwner(Networking.LocalPlayer, go);    // respawned once the ownership arrives
        return false;
    }

    public override void OnOwnershipTransferred(StageTimePlayer player)
    {
        if (respawnPending && player != null && player.isLocal) TryRespawn();
    }

    /// <summary>A PC player can put the headset on or take it off while the world runs: read VR again.</summary>
    public override void OnInputDeviceChanged()
    {
        bool wasInVR = isInVR;
        ReadVR();
        if (isInVR == wasInVR || !heldLocally) return;
        pickup.UseText = isInVR ? vrUseText : "";
        gripRenderer.enabled = isInVR;
        otherGripRenderer.enabled = isInVR;
        if (isInVR)
        {
            targetTransform.localScale = Vector3.one;
            otherPickup.pickupable = true;
        }
    }

    private void ReadVR()
    {
        StageTimePlayer local = Networking.LocalPlayer;
        isInVR = local != null && local.IsUserInVR();
    }

    public override void OnPickup()
    {
        heldLocally = true;
        StageTimePlayer local = Networking.LocalPlayer;
        // VRCBCE takes both grips (holding this one already took it). A bridge lock the last holder left behind (they
        // left, or the cue was taken from them) must not steer the new holder's cue.
        Networking.SetOwner(local, otherPickup.gameObject);
        otherHand._ClearLock();

        if (isInVR)
        {
            targetTransform.localScale = Vector3.one;
            otherPickup.pickupable = true; // the other hand may now take the second grip
            pickup.UseText = vrUseText;
        }
        else
        {
            // Desktop and phones don't use the second grip.
            gripRenderer.enabled = false;
            otherGripRenderer.enabled = false;
        }

        table._LocalPlayerPickedUpCue();
    }

    public override void OnDrop()
    {
        heldLocally = false;
        ResetTarget();
        otherPickup.Drop();

        if (isArmed)
        {
            isArmed = false;
            table._EndHit();
        }

        if (!isInVR)
        {
            // VRCBCE: a desktop player's cue goes back to the table (and the desktop view closes: it reads the table).
            gripRenderer.enabled = true;
            otherGripRenderer.enabled = true;
            pickup.UseText = "";
            respawnPending = true;
            TryRespawn();
        }

        table._LocalPlayerDroppedCue();
    }

    public override void OnPickupUseDown()
    {
        if (!isInVR) return; // desktop and phones use Use in the desktop view

        isArmed = true;
        positionAtStartOfArming = transform.position;
        normalizedLineOfCueWhenArmed = (otherHand.TargetPosition - positionAtStartOfArming).normalized;
        table._StartHit();
    }

    public override void OnPickupUseUp()
    {
        if (!isArmed) return;
        isArmed = false;
        table._EndHit();
    }

    /// <summary>Hides the other-hand grip until this grip is held (VRCBCE ResetTarget).</summary>
    private void ResetTarget()
    {
        targetTransform.localScale = Vector3.zero;
        otherPickup.pickupable = false;
    }
}
