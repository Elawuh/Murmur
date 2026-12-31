using System.Numerics;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Shader;
using Murmur.Core;

namespace Murmur.Game;

// The hair colour of everyone near, as the game draws it. Of whoever talked it is remembered for when they are gone.
public sealed unsafe class Hair(Dictionary<string, HairLook> known)
{
    private const int Most = 400;

    public Func<IEnumerable<(string Name, string World, HairLook Look)>> Read = ReadInGame;
    private Dictionary<string, HairLook> near = [];
    private bool warned;

    public HairLook? Of(string name) => near.TryGetValue(name, out var look) || known.TryGetValue(name, out look) ? look : null;

    // True when someone who is in the chat looks different now.
    public bool Refresh(Func<string, string, bool> talked)
    {
        var changed = false;
        var now = new Dictionary<string, HairLook>();
        try
        {
            foreach (var (name, world, look) in Read())
            {
                if (!talked(name, world))
                {
                    now.TryAdd(name, look);
                    continue;
                }

                now[name] = look;
                if (known.TryGetValue(name, out var was) && was == look)
                    continue;
                known[name] = look;
                changed = true;
            }
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not look up hair colours. Further failures are not logged.");
            warned = true;
        }

        near = now;
        foreach (var name in known.Keys.Where(k => !now.ContainsKey(k)).Take(known.Count - Most).ToList())
            known.Remove(name);
        return changed;
    }

    public void Clear() => near.Clear();

    private static List<(string, string, HairLook)> ReadInGame()
    {
        var found = new List<(string, string, HairLook)>();
        if (Svc.ClientState.IsPvP)
            return found;
        foreach (var p in Svc.Objects.OfType<IPlayerCharacter>())
            if (LookOf((GameObject*)p.Address) is { } look && p.Name.TextValue is { Length: > 0 } name)
                found.Add((name, p.HomeWorld.ValueNullable?.Name.ExtractText() ?? "", look));
        return found;
    }

    private static HairLook? LookOf(GameObject* person)
    {
        var body = (CharacterBase*)person->DrawObject;
        // Turned into something else, or not loaded yet.
        if (
            body == null
            || body->GetObjectType() != FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType.CharacterBase
            || body->GetModelType() != CharacterBase.ModelType.Human
        )
            return null;
        var human = (Human*)body;
        var colours = human->CustomizeParameterCBuffer;
        if (colours == null || colours->UnsafeSourcePointer == null || colours->ByteSize < sizeof(CustomizeParameter))
            return null;
        var all = (CustomizeParameter*)colours->UnsafeSourcePointer;
        return new HairLook(Colour(all->MainColor), human->Customize.Highlights ? Colour(all->MeshColor) : 0);
    }

    // The game has them squared.
    private static uint Colour(Vector3 c)
    {
        static uint Part(float v) => (uint)MathF.Round(MathF.Sqrt(Math.Clamp(v, 0, 1)) * 255);
        return Part(c.X) | (Part(c.Y) << 8) | (Part(c.Z) << 16) | 0xFF000000;
    }
}
