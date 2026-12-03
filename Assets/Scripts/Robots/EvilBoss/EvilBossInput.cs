using UnityEngine;

/// <summary>
/// Virtual controller of the Evil Boss: the same <see cref="IPlayerInput"/> the player's rig reads
/// (movement, stick aim, per-arm grab and attack buttons), written by <see cref="EvilBossBrain"/>.
/// One-frame flags (JumpDown, ...Down, ...Up) are cleared in LateUpdate like the player's reader.
/// </summary>
[DefaultExecutionOrder(-60)]
public class EvilBossInput : MonoBehaviour, IPlayerInput {
    public Vector2 Movement { get; private set; }
    public Vector2 Aim { get; private set; }
    public bool AimIsScreenPosition => false;
    public bool JumpPressed { get; private set; }
    public bool JumpDown { get; private set; }
    public bool CrouchHeld => false;

    public bool LeftGrabDown { get; private set; }
    public bool LeftGrabHeld { get; private set; }
    public bool LeftGrabUp { get; private set; }
    public uint LeftGrabPressSequence { get; private set; }

    public bool RightGrabDown { get; private set; }
    public bool RightGrabHeld { get; private set; }
    public bool RightGrabUp { get; private set; }
    public uint RightGrabPressSequence { get; private set; }

    public bool LeftAttackDown { get; private set; }
    public bool LeftAttackHeld { get; private set; }
    public bool LeftAttackUp { get; private set; }
    public uint LeftAttackPressSequence { get; private set; }

    public bool RightAttackDown { get; private set; }
    public bool RightAttackHeld { get; private set; }
    public bool RightAttackUp { get; private set; }
    public uint RightAttackPressSequence { get; private set; }

    private uint pressSequence;

    /// <summary>Sets the horizontal walk input (-1 left, 1 right).</summary>
    public void SetMovement(float horizontal) {
        Movement = new Vector2(Mathf.Clamp(horizontal, -1f, 1f), 0f);
    }

    /// <summary>Sets the stick aim: direction from the shoulder, length 0..1 = reach.</summary>
    public void SetAim(Vector2 aim) {
        Aim = Vector2.ClampMagnitude(aim, 1f);
    }

    /// <summary>Presses jump for one frame.</summary>
    public void PressJump() {
        JumpDown = true;
        JumpPressed = true;
    }

    /// <summary>Holds or releases one arm's grab button.</summary>
    public void SetGrabHeld(CowboyArmSide arm, bool held) {
        if (arm == CowboyArmSide.Left) {
            if (held && !LeftGrabHeld) {
                LeftGrabDown = true;
                LeftGrabPressSequence = NextSequence();
            } else if (!held && LeftGrabHeld) {
                LeftGrabUp = true;
            }

            LeftGrabHeld = held;
            return;
        }

        if (held && !RightGrabHeld) {
            RightGrabDown = true;
            RightGrabPressSequence = NextSequence();
        } else if (!held && RightGrabHeld) {
            RightGrabUp = true;
        }

        RightGrabHeld = held;
    }

    /// <summary>Holds or releases one arm's attack button.</summary>
    public void SetAttackHeld(CowboyArmSide arm, bool held) {
        if (arm == CowboyArmSide.Left) {
            if (held && !LeftAttackHeld) {
                LeftAttackDown = true;
                LeftAttackPressSequence = NextSequence();
            } else if (!held && LeftAttackHeld) {
                LeftAttackUp = true;
            }

            LeftAttackHeld = held;
            return;
        }

        if (held && !RightAttackHeld) {
            RightAttackDown = true;
            RightAttackPressSequence = NextSequence();
        } else if (!held && RightAttackHeld) {
            RightAttackUp = true;
        }

        RightAttackHeld = held;
    }

    /// <summary>Releases every button and stops walking.</summary>
    public void ReleaseAll() {
        SetMovement(0f);
        SetGrabHeld(CowboyArmSide.Left, false);
        SetGrabHeld(CowboyArmSide.Right, false);
        SetAttackHeld(CowboyArmSide.Left, false);
        SetAttackHeld(CowboyArmSide.Right, false);
        JumpPressed = false;
    }

    private uint NextSequence() {
        pressSequence++;
        return pressSequence;
    }

    private void LateUpdate() {
        JumpDown = false;
        JumpPressed = false;
        LeftGrabDown = RightGrabDown = false;
        LeftGrabUp = RightGrabUp = false;
        LeftAttackDown = RightAttackDown = false;
        LeftAttackUp = RightAttackUp = false;
    }
}
