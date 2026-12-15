using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace PongalRush.EditorTools
{
    /// <summary>
    /// Kenney Mini Characters (CC0) as fighters. All six share one skeleton, so one Animator Controller built from
    /// character-male-a's embedded clips drives every one of them.
    /// Parameters match FighterAnimator: Speed, Grounded, Punch (boost), Scared (bump), Victory, Defeat. Racers sit in the 'drive' pose.
    /// </summary>
    public static class KenneyCharacters
    {
        public const string Folder = KenneyDecor.Root + "/MiniCharacters";
        const string ControllerPath = "Assets/Art/Animation/PV_MiniCharacter.controller";
        public const float FighterHeight = 1.6f;

        public static bool Available => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{ArtImportRules.AnimSource}.fbx") != null;

        public static GameObject Model(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{name}.fbx");

        static string _clipSource;
        static AnimationClip Clip(string name)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(_clipSource ?? $"{Folder}/{ArtImportRules.AnimSource}.fbx")
                .OfType<AnimationClip>().FirstOrDefault(c => c.name == name);
            if (clip == null) Debug.LogWarning("[PV] Mini Characters clip missing: " + name);
            return clip;
        }

        public static RuntimeAnimatorController BuildController() { _clipSource = null; return Build(ControllerPath); }


        static RuntimeAnimatorController Build(string controllerPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(controllerPath));
            AssetDatabase.DeleteAsset(controllerPath);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Punch", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Victory", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Defeat", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Scared", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Down", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Sit", AnimatorControllerParameterType.Bool);
            ac.parameters = ac.parameters.Select(p => { if (p.name == "Grounded") p.defaultBool = true; return p; }).ToArray();

            var sm = ac.layers[0].stateMachine;
            // seated in the cart the whole race: drive pose, a jolt on bumps, a lean on boost; cheer or shrug at the end
            var drive = sm.AddState("Drive"); drive.motion = Clip("drive");
            sm.defaultState = drive;
            var boost = sm.AddState("Boost"); boost.motion = Clip("holding-both-shoot"); boost.speed = 1.6f;
            var bump = sm.AddState("Bump"); bump.motion = Clip("emote-no"); bump.speed = 2.4f;
            var win = sm.AddState("Victory"); win.motion = Clip("emote-yes");
            var lose = sm.AddState("Defeat"); lose.motion = Clip("emote-no"); lose.speed = 0.7f;

            AnimatorStateTransition T(AnimatorState from, AnimatorState to, float dur, float? exit = null)
            {
                var t = from.AddTransition(to);
                t.duration = dur; t.hasExitTime = exit.HasValue; if (exit.HasValue) t.exitTime = exit.Value;
                return t;
            }
            T(boost, drive, 0.15f, 0.8f);
            T(bump, drive, 0.1f, 0.7f);
            T(lose, drive, 0.3f, 0.95f);

            AnimatorStateTransition Any(AnimatorState to, string trigger, float dur)
            {
                var t = sm.AddAnyStateTransition(to);
                t.duration = dur; t.canTransitionToSelf = false; t.hasExitTime = false;
                t.AddCondition(AnimatorConditionMode.If, 0, trigger);
                return t;
            }
            Any(boost, "Punch", 0.08f);
            Any(bump, "Scared", 0.05f);
            Any(win, "Victory", 0.2f);
            Any(lose, "Defeat", 0.2f);

            EditorUtility.SetDirty(ac);
            return ac;
        }

        /// <summary>Instantiates the model under the fighter's Visual root, scaled to fighter height, with the shared controller.</summary>
        public static GameObject Attach(string modelName, Transform visual, RuntimeAnimatorController controller)
            => AttachModel(Model(modelName), visual, controller, FighterHeight);

        public static GameObject AttachModel(GameObject src, Transform visual, RuntimeAnimatorController controller, float height)
        {
            if (src == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, visual);
            go.name = "Model";
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            float s = height / Mathf.Max(0.01f, b.size.y);
            go.transform.localScale = Vector3.one * s;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            var anim = go.GetComponent<Animator>();
            if (anim == null) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.quality = SkinQuality.Bone2;
                smr.updateWhenOffscreen = false;
            }
            return go;
        }
    }
}
