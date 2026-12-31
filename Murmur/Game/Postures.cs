using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Murmur.Core;
using PoseType = FFXIVClientStructs.FFXIV.Client.Game.Control.EmoteController.PoseType;

namespace Murmur.Game;

public static unsafe class Postures
{
    public static Func<Poses> Now = Read;

    private static Poses Read()
    {
        var state = PlayerState.Instance();
        int Picked(PoseType type) => state->CurrentPose(type);
        if (Svc.Objects.LocalPlayer is not { } me)
            return new Poses(EmoteFiles.Standing, 0, 0, 0, null);
        var character = (Character*)me.Address;
        // It can be none of them, while something else goes on.
        var kindOf = character->EmoteController.GetPoseKind();
        PoseType? type = kindOf is >= 0 and <= (int)PoseType.Accessory ? (PoseType)kindOf : null;
        var posture =
            character->Mode is CharacterModes.Mounted or CharacterModes.RidingPillion ? EmoteFiles.Mounted
            : type == PoseType.Sit ? EmoteFiles.Chair
            : type == PoseType.GroundSit ? EmoteFiles.Ground
            : EmoteFiles.Standing;
        PoseKind? kind = type switch
        {
            PoseType.Idle => PoseKind.Idle,
            PoseType.Sit => PoseKind.Chair,
            PoseType.GroundSit => PoseKind.Ground,
            PoseType.Doze => PoseKind.Doze,
            PoseType.Umbrella => PoseKind.Parasol,
            PoseType.Accessory => PoseKind.Accessory,
            // With a weapon it is another file for each job.
            _ => null,
        };
        // After the last one it starts over.
        var next = 0;
        if (
            kind is not null
            && type is { } t
            && Picked(t) is var at
            && at < FFXIVClientStructs.FFXIV.Client.Game.Control.EmoteController.GetAvailablePoses(t)
        )
            next = at + 1;
        return new Poses(
            posture,
            Picked(PoseType.Sit),
            Picked(PoseType.GroundSit),
            Picked(PoseType.Doze),
            kind is { } k ? EmoteFiles.Pose(k, next) : null
        );
    }
}
