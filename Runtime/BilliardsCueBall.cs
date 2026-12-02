using StageTime.SDK;
using UnityEngine;

/// <summary>
/// Plays a "bonk" when the cue ball, flying off the table, hits a player fast enough (VRCBCE
/// CueBallOffTableController). On the Cue Ball; the table throws it with Unity physics when it leaves the table.
/// </summary>
public class BilliardsCueBall : StageTimeBehaviour
{
    public AudioSource source;
    public Rigidbody body;
    [Tooltip("Slowest speed (m/s) that bonks (VRCBCE requiredVelocity).")]
    public float requiredVelocity = 0.1f;

    public override void OnPlayerCollisionEnter(StageTimePlayer player)
    {
        if (source != null && body != null && body.linearVelocity.magnitude > requiredVelocity) source.Play();
    }
}
