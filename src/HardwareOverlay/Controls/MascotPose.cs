// Big Eye mascot. Copyright (c) 2026 bbbAt0n. All rights reserved.
// NOT covered by the MIT License: see MASCOT-LICENSE.md. Do not reuse outside Big Eye.

namespace HardwareOverlay.Controls;

/// <summary>Everything that changes from frame to frame. Angles are radians.</summary>
internal struct MascotPose
{
    /// <summary>Seconds since the mascot started; drives particles.</summary>
    public float Time;

    /// <summary>Head turn: positive looks toward the viewer's right.</summary>
    public float HeadYaw;
    public float HeadDx;
    public float HeadDy;
    /// <summary>Moves the face features down the skull, so the head reads as looking down.</summary>
    public float LookDown;

    /// <summary>-1 (breathed out) .. 1 (breathed in).</summary>
    public float Breath;
    /// <summary>Whole-body sideways shake, in pixels.</summary>
    public float BodyDx;

    /// <summary>How much of each eye the lids cover: 0 open .. 1 closed.</summary>
    public float LidCover;

    // Arms: angle from hanging straight down, positive = away from the body.
    // Upper is the shoulder-to-elbow segment, Fore the elbow-to-wrist segment (both measured in the world).
    public float LeftUpper, LeftFore, RightUpper, RightFore;

    /// <summary>0 normal .. 1 veins glowing red and skin flushed.</summary>
    public float Heat;

    public int SweatDrops;
    public bool Steam;
    public bool Snore;
}
