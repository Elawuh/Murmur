using System.Text;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;
using Murmur.Core;
using SceneObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Object;
using SceneType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Murmur.Game;

public readonly record struct LoadedFile(string Name, long Bytes, bool Model);

// The modded models and textures the game has loaded for a character.
public static unsafe class LoadedFiles
{
    public static List<LoadedFile>? Read(nint address)
    {
        var body = ((GameObject*)address)->DrawObject;
        if (body == null)
            return null;
        var found = new Dictionary<nint, LoadedFile>();
        AddCharacter((SceneObject*)body, found);
        // Weapons hang off the body, in a ring.
        var first = body->ChildObject;
        var child = first;
        for (var i = 0; child != null && i < 16; i++)
        {
            AddCharacter(child, found);
            child = child->NextSiblingObject;
            if (child == first)
                break;
        }

        return found.Values.DistinctBy(f => f.Name).ToList();
    }

    private static void AddCharacter(SceneObject* o, Dictionary<nint, LoadedFile> found)
    {
        if (o->GetObjectType() != SceneType.CharacterBase)
            return;
        var c = (CharacterBase*)o;
        if (c->Models == null || c->SlotCount is < 0 or > 64)
            return;
        for (var i = 0; i < c->SlotCount; i++)
        {
            var model = c->Models[i];
            if (model == null)
                continue;
            if (model->ModelResourceHandle != null && Modded(&model->ModelResourceHandle->ResourceHandle) is { } file)
                found.TryAdd((nint)model->ModelResourceHandle, new LoadedFile(file, 0, true));
            AddTextures(model, found);
        }
    }

    private static void AddTextures(Model* model, Dictionary<nint, LoadedFile> found)
    {
        if (model->Materials == null || model->MaterialCount is < 0 or > 64)
            return;
        for (var i = 0; i < model->MaterialCount; i++)
        {
            var material = model->Materials[i];
            if (material == null || material->Textures == null || material->TextureCount > 64)
                continue;
            for (var n = 0; n < material->TextureCount; n++)
            {
                var handle = material->Textures[n].Texture;
                if (handle == null || handle->Texture == null || found.ContainsKey((nint)handle))
                    continue;
                if (Modded(&handle->ResourceHandle) is not { } file)
                    continue;
                var t = handle->Texture;
                found[(nint)handle] = new LoadedFile(
                    file,
                    ModCost.TextureSize((uint)t->TextureFormat, t->ActualWidth, t->ActualHeight, t->MipLevel, t->ArraySize),
                    false
                );
            }
        }
    }

    public static string? Modded(ResourceHandle* handle)
    {
        var name = handle->FileName.AsSpan();
        if (name.Length > 1024 || !name.Contains((byte)':'))
            return null;
        var text = Encoding.UTF8.GetString(name);
        return ModCost.FileOnDisk(text) is null ? null : text;
    }
}
