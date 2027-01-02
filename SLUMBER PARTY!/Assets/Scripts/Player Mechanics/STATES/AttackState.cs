using Combat;
using System.Collections.Generic;
using System.Linq;
using Unity.VisualScripting;
using UnityEngine;
using static UnityEngine.Rendering.DebugUI;

public class AttackState : CharacterState
{
    // player's character data stores moves (MoveData scriptables) which contain everything from the move type down to the hitboxes. access that?
    private MoveData m_MoveData;
    private float start;
    private float active;
    private float recovery;

    private bool canMove;

    private float timer;
    private float endTime;

    private List<HitboxController> activeHitboxes = new List<HitboxController>();
    private Dictionary<HitboxData, bool> spawned = new Dictionary<HitboxData, bool>();

    private HashSet<AttackMovement> activeMovements = new HashSet<AttackMovement>();

    private HashSet<AttackMovement> executed = new HashSet<AttackMovement>();

    public AttackState(CharacterController controller, CharacterStateMachine stateMachine)
        : base(controller, stateMachine) { }

    public override void SetMove(int moveIndex)
    {
        m_MoveData = controller.data.moves[moveIndex];
        canMove = m_MoveData.canMove;

        if (!controller.isGrounded()
            && this.m_MoveData.aerial != null)
        {
            controller.animator.SetBool("notGrounded", true);
            m_MoveData = m_MoveData.aerial;
            Debug.Log($"Aerial: {m_MoveData.name}");
        }

        m_MoveData = controller.data.moves[moveIndex];
        controller.animator.SetInteger("attackIndex", moveIndex);
    }

    // Called ONCE when entering the state
    public override void Enter()
    {
        controller.setAttackTrue();

        // start animation by startup
        controller.animator.SetBool("isAttacking", true);
        controller.animator.Play("Attack", 0, 0f);

        foreach (var h in m_MoveData.hitboxes)
            spawned[h] = false;

        start = FrameToSeconds(m_MoveData.startup);
        active = FrameToSeconds(m_MoveData.active);
        recovery = FrameToSeconds(m_MoveData.recovery);
        endTime = start + active + recovery;

        activeMovements.Clear();
        executed.Clear();

        timer = 0;
    }

    // Called ONCE when exiting the state
    public override void Exit()
    {
        DespawnHitboxes();
        controller.setAttackFalse();
        timer = 0;

        // exit once animation / recovery frames finish
        controller.animator.SetBool("isAttacking", false);
    }

    // Called every frame
    public override void UpdateLogic()
    {
        timer += Time.deltaTime;

        UpdateMovements();

        // startup -> active (Enter Active Frame Duration)
        if (timer >= start && timer < start + active)
        {
            SpawnHitboxes();
            DespawnHitboxes();
        }
        
        if (timer >= endTime)
        {
            if (!controller.isGrounded())
            {
                controller.RequestFall();
                return;
            }
            else
            {
                controller.animator.SetBool("notGrounded", false);
                controller.RequestIdle();
                return;
            }
        }
    }

    // Called every physics frame
    public override void UpdatePhysics()
    {
        // check if current frame is an active frame

        // slightly halt movement while attacking

        if (activeMovements.Count > 0)
        {
            var movement = activeMovements.First();
            Vector2 velocity = movement.velocity;

            if (movement.relativeToFacing)
            {
                velocity.x *= controller.facing;
                Debug.Log($"Moving!: {velocity}");
            }

            controller.rb.linearVelocity = velocity;
            return;
        }

        if (canMove)
        {
            controller.rb.linearVelocity = new Vector2(
                controller.MoveDirection.Value.x *
                (controller.playerSpeed * 0.8f),
                controller.rb.linearVelocity.y
            );
        }
        else
        {
            controller.rb.linearVelocity = new Vector2(
                0,
                controller.rb.linearVelocity.y
            );
        }
    }

    float FrameToSeconds(int frames) { return frames / 24f; }

    private void SpawnHitboxes()
    {
        // for each hitbox in MoveData.hitboxes, add hitbox to activeHitboxes when timer (float) = HitboxData.startFrame
        for (int i = 0; i < m_MoveData.hitboxes.Length; i++)
        {
            var hb = m_MoveData.hitboxes[i];
            float startTime = start + FrameToSeconds(hb.startFrame);

            if (spawned[hb]) { continue; } // avoid re-adding hitbox

            if (!spawned[hb] && timer >= startTime) // if current frame is hitbox's startFrame, instantiate
            {
                spawned[hb] = true;
                GameObject hitbox = GameObject.Instantiate(hb.HitboxPrefab, controller.hitboxParent);

                var hb_controller = hitbox.GetComponent<HitboxController>();

                // pass the move index (current move) and i (this hitbox's index)
                int moveIdx = controller.data.moves.IndexOf(m_MoveData);
                hb_controller.Setup(hb, controller, moveIdx, i); // apply HitboxData to hitbox item

                activeHitboxes.Add(hb_controller);
            }
        }
    }

    private void DespawnHitboxes()
    {
        for (int i = activeHitboxes.Count - 1; i >= 0; i--)
        {
            var hb = activeHitboxes[i];
            float endTime = start + FrameToSeconds(hb.data.endFrame);

            if (timer >= endTime)
            {
                hb.Disable();
                GameObject.Destroy(hb.gameObject);

                activeHitboxes.RemoveAt(i);
            }
        }
    }

    private void UpdateMovements()
    {
        if (m_MoveData.movements == null) return;

        foreach (var movement in m_MoveData.movements)
        {
            float moveStart = start + FrameToSeconds(movement.startFrame);
            float moveEnd = moveStart + FrameToSeconds(movement.duration);

            if (timer >= moveStart && timer < moveEnd)
            {

                activeMovements.Add(movement);
            } else
            {
                activeMovements.Remove(movement);
            }
        }
    }
}
