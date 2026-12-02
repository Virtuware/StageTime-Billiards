using StageTime.SDK;

/// <summary>
/// Tells a <see cref="BilliardsTable"/> when the local player comes near it or walks away (VRCBCE's
/// TriggerEventTriggerer on the LocalPlayerSensor). Needs a trigger collider on the same object.
/// </summary>
public class BilliardsPlayerSensor : StageTimeBehaviour
{
    public BilliardsTable table;

    public override void OnPlayerTriggerEnter(StageTimePlayer player)
    {
        if (player != null && player.isLocal) table.SendCustomEvent("_LocalPlayerEnteredAreaNearTable");
    }

    public override void OnPlayerTriggerExit(StageTimePlayer player)
    {
        if (player != null && player.isLocal) table.SendCustomEvent("_LocalPlayerLeftAreaNearTable");
    }
}
