using System.Diagnostics;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.Graphics.Vfx;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;
using SceneObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Object;
using SceneType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;
using SceneWorld = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.World;

namespace Murmur.Game;

// Gear and weapons keep their effects in a list, one for each slot. Others hang off the body, or stand on their own in the
// world with the one who cast them written on them.
public static unsafe class RunningEffects
{
    private const int MostObjects = 30000;

    private static bool told;

    public static HashSet<nint> Modded(IReadOnlyList<nint> people)
    {
        var clock = Stopwatch.StartNew();
        var found = new HashSet<nint>();
        var casters = new Dictionary<uint, nint>();
        int left = MostObjects,
            all = 0,
            theirs = 0;
        foreach (var address in people)
        {
            var person = (GameObject*)address;
            if (person->EntityId is not (0 or 0xE0000000))
                casters[person->EntityId] = address;
            if (person->DrawObject != null)
                Below((SceneObject*)person->DrawObject, address, 0);
        }

        var world = SceneWorld.Instance();
        if (world != null)
        {
            var first = world->ChildObject;
            for (var o = first; o != null && left-- > 0; )
            {
                if (o->GetObjectType() == SceneType.VfxObject)
                {
                    all++;
                    var effect = (VfxObject*)o;
                    if (
                        casters.TryGetValue((uint)effect->StaticCaster, out var caster)
                        || casters.TryGetValue((uint)effect->ActorCaster, out caster)
                    )
                        Check(effect->VfxResourceInstance, caster);
                }
                o = o->NextSiblingObject;
                if (o == first)
                    break;
            }
        }

        if (!told)
        {
            told = true;
            Svc.Log.Info(
                "Effects read: {All} in the world, {Theirs} from {People} pairs, {Modded} of them with modded ones, {Seen} objects in {Ms:0.0} ms",
                all,
                theirs,
                people.Count,
                found.Count,
                MostObjects - left,
                clock.Elapsed.TotalMilliseconds
            );
        }
        return found;

        void Below(SceneObject* parent, nint owner, int depth)
        {
            if (
                parent->GetObjectType() == SceneType.CharacterBase
                && ((CharacterBase*)parent) is var body
                && body->VfxResourceInstances != null
            )
                foreach (var worn in body->VfxResourceInstancesSpan)
                    Check(worn.Value, owner);
            var first = parent->ChildObject;
            for (var o = first; o != null && left-- > 0; )
            {
                var type = o->GetObjectType();
                if (type == SceneType.VfxObject)
                    Check(((VfxObject*)o)->VfxResourceInstance, owner);
                else if (type == SceneType.CharacterBase && depth < 3)
                    Below(o, owner, depth + 1);
                o = o->NextSiblingObject;
                if (o == first)
                    break;
            }
        }

        void Check(VfxResourceInstance* made, nint owner)
        {
            if (made == null)
                return;
            theirs++;
            if (made->VfxResourceObject == null)
                return;
            var file = made->VfxResourceObject->ApricotResourceHandle;
            if (file != null && LoadedFiles.Modded((ResourceHandle*)file) is not null)
                found.Add(owner);
        }
    }
}
