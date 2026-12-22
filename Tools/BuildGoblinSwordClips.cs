using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEditor.Animations;

// Run only inside the isolated import project made by RunGoblinSwordChecks.ps1.
public static class BuildGoblinSwordClips
{
    [Serializable] public class Layout { public string enemyName, outputFolder; public bool metadataOnly; public Sheet[] sheets; }
    [Serializable] public class Slice { public float x,y,width,height,pivotX,pivotY; }
    [Serializable] public class Sheet { public string path, action, direction; public string[] rowDirections; public Slice[] rects; public int cols, rows; public float ppu, pivotY, fps; }
    [Serializable] public class Entry { public string action, direction, clipPath, clipGuid, spriteGuid; public long spriteId; public int frames; }
    [Serializable] public class Catalog { public List<Entry> entries = new List<Entry>(); }
    public static void Run()
    {
        try
        {
            var layout = JsonUtility.FromJson<Layout>(File.ReadAllText("layout.json"));
            string enemyName=string.IsNullOrEmpty(layout.enemyName)?"GoblinSword":layout.enemyName;
            string outputFolder=string.IsNullOrEmpty(layout.outputFolder)?"Assets/Art/Enemies/Goblin_Sword/Animation":layout.outputFolder;
            var catalog = new Catalog();
            Directory.CreateDirectory(outputFolder);
            AssetDatabase.Refresh();
            foreach (var sheet in layout.sheets)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(sheet.path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Multiple;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.maxTextureSize = 4096;
                importer.spritePixelsPerUnit = sheet.ppu;
                importer.SaveAndReimport();
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(sheet.path);
                int width = texture.width / sheet.cols, height = texture.height / sheet.rows;
                var factories = new SpriteDataProviderFactories();
                factories.Init();
                var provider = factories.GetSpriteEditorDataProviderFromObject(importer);
                provider.InitSpriteEditorDataProvider();
                var previous = provider.GetSpriteRects();
                var metadata = new SpriteRect[sheet.cols * sheet.rows];
                for (int i = 0; i < metadata.Length; i++)
                    metadata[i] = new SpriteRect {
                        name = enemyName+"_"+sheet.action+"_"+(sheet.rowDirections!=null&&sheet.rowDirections.Length>0?sheet.rowDirections[i/sheet.cols]+"_"+(i%sheet.cols).ToString("D2"):sheet.direction+"_"+i.ToString("D2")),
                        rect = sheet.rects!=null&&sheet.rects.Length>i ? new Rect(sheet.rects[i].x,texture.height-sheet.rects[i].y-sheet.rects[i].height,sheet.rects[i].width,sheet.rects[i].height) : new Rect(i % sheet.cols * width, (sheet.rows-1-i/sheet.cols)*height,width,height),
                        alignment = SpriteAlignment.Custom, pivot = sheet.rects!=null&&sheet.rects.Length>i ? new Vector2(sheet.rects[i].pivotX,sheet.rects[i].pivotY) : new Vector2(.5f, sheet.pivotY),
                        spriteID = i < previous.Length ? previous[i].spriteID : GUID.Generate()
                    };
                provider.SetSpriteRects(metadata);
                provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(
                    metadata.Select(s=>new SpriteNameFileIdPair(s.name,s.spriteID)));
                provider.Apply();
                importer.SaveAndReimport();
                var sprites = AssetDatabase.LoadAllAssetsAtPath(sheet.path).OfType<Sprite>().OrderBy(s=>s.name).ToArray();
                if (sprites.Length != metadata.Length) throw new Exception("Slice count mismatch: "+sheet.path);
                if(layout.metadataOnly)continue;
                string[] directions=sheet.rowDirections!=null&&sheet.rowDirections.Length>0?sheet.rowDirections:new[]{sheet.direction};
                foreach(string direction in directions)
                {
                var frames=sprites.Where(s=>s.name.StartsWith(enemyName+"_"+sheet.action+"_"+direction+"_",StringComparison.Ordinal)).ToArray();
                var clip = new AnimationClip { name = enemyName+"_"+sheet.action+"_"+direction, frameRate=sheet.fps };
                bool loop = sheet.action == "Idle" || sheet.action == "Walk" || sheet.action == "Run" || sheet.action == "Charge" || sheet.action == "Vulnerable";
                var keys = new ObjectReferenceKeyframe[frames.Length];
                for (int i=0;i<frames.Length;i++) keys[i]=new ObjectReferenceKeyframe{time=i/sheet.fps,value=frames[i]};
                AnimationUtility.SetObjectReferenceCurve(clip,new EditorCurveBinding{path="",type=typeof(SpriteRenderer),propertyName="m_Sprite"},keys);
                var settings=AnimationUtility.GetAnimationClipSettings(clip);settings.loopTime=loop;settings.stopTime=frames.Length/sheet.fps;
                AnimationUtility.SetAnimationClipSettings(clip,settings);
                string clipPath=outputFolder+"/"+clip.name+".anim";
                var existing=AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
                if(existing==null)AssetDatabase.CreateAsset(clip,clipPath);
                else { EditorUtility.CopySerialized(clip,existing);UnityEngine.Object.DestroyImmediate(clip);clip=existing; }
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(frames[0],out string spriteGuid,out long spriteId);
                catalog.entries.Add(new Entry{action=sheet.action,direction=direction,clipPath=clipPath,
                    clipGuid=AssetDatabase.AssetPathToGUID(clipPath),spriteGuid=spriteGuid,spriteId=spriteId,frames=frames.Length});
                }
            }
            if(layout.metadataOnly){AssetDatabase.SaveAssets();Debug.Log("UNOTH_RECTS_PASS "+enemyName+" "+layout.sheets.Length+" existing sheets; no clips or controllers changed");EditorApplication.Exit(0);return;}
            string controllerPath=outputFolder+"/"+enemyName+".controller";
            var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) ?? AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var machine=controller.layers[0].stateMachine;
            foreach(var entry in catalog.entries)
            {
                var animation=AssetDatabase.LoadAssetAtPath<AnimationClip>(entry.clipPath);
                var state=machine.states.FirstOrDefault(s=>s.state.name==animation.name).state ?? machine.AddState(animation.name);
                state.motion=animation;state.writeDefaultValues=false;
                if(entry.action=="Idle"&&entry.direction=="Down")machine.defaultState=state;
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText("catalog.json",JsonUtility.ToJson(catalog,true));
            Debug.Log("UNOTH_ENEMY_IMPORT_PASS "+enemyName+" "+catalog.entries.Count+" clips, "+catalog.entries.Sum(e=>e.frames)+" authored sprites");
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
    }
}
