using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Narazaka.VRChat.CostumeClippingChecker.Editor
{
    public sealed class ClippingCheckerWindow : EditorWindow
    {
        const float MinArea = 1;

        [Serializable]
        sealed class Cloth
        {
            public SkinnedMeshRenderer Renderer;
            public bool Enabled;
        }

        [SerializeField] GameObject _avatar;
        [SerializeField] SkinnedMeshRenderer _body;
        [SerializeField] List<Cloth> _clothes = new List<Cloth>();
        [SerializeField] bool _ignoreDeletion;
        [SerializeField] bool _showClothes;
        [SerializeField] Vector2 _scroll;
        List<ClippingResult> _results;
        ClippingResult _selected;
        ClippingPreview _preview;

        [MenuItem("Tools/Costume Clipping Checker")]
        static void Open() => GetWindow<ClippingCheckerWindow>("Costume Clipping Checker");

        void OnEnable()
        {
            if (_avatar == null && Selection.activeGameObject != null)
            {
                var animator = Selection.activeGameObject.GetComponentsInParent<Animator>(true).LastOrDefault();
                if (animator != null) SetAvatar(animator.gameObject);
            }
        }

        void OnDisable() => Clear();

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Max(320, position.width * 0.45f))))
                {
                    _scroll = EditorGUILayout.BeginScrollView(_scroll);
                    DrawSettings();
                    if (_results != null) DrawResults();
                    EditorGUILayout.EndScrollView();
                }

                var rect = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                if (_preview == null) return;
                _preview.Draw(rect);
                if (Event.current.type == EventType.Used) Repaint();
            }
        }

        void DrawSettings()
        {
            using (var check = new EditorGUI.ChangeCheckScope())
            {
                var avatar = (GameObject)EditorGUILayout.ObjectField("アバター", _avatar, typeof(GameObject), true);
                if (check.changed) SetAvatar(avatar);
            }

            if (_avatar == null)
            {
                EditorGUILayout.HelpBox("アバターを指定してください", MessageType.Info);
                return;
            }

            var animator = _avatar.GetComponent<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                EditorGUILayout.HelpBox("Humanoid のアバターではないため、姿勢を取らせられません", MessageType.Error);
                return;
            }

            _body = (SkinnedMeshRenderer)EditorGUILayout.ObjectField("体のメッシュ", _body, typeof(SkinnedMeshRenderer), true);
            _showClothes = EditorGUILayout.Foldout(_showClothes, $"調べる服（{_clothes.Count(c => c.Enabled)} / {_clothes.Count}）", true);
            if (_showClothes)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    foreach (var cloth in _clothes.Where(c => c.Renderer != null))
                    {
                        cloth.Enabled = EditorGUILayout.ToggleLeft(cloth.Renderer.name, cloth.Enabled);
                    }
                }
            }

            _ignoreDeletion = EditorGUILayout.ToggleLeft(new GUIContent("Shape Changer が削除する肌も調べる",
                "素体隠しを外したら貫通するかを確かめるときに使います"), _ignoreDeletion);
            using (new EditorGUI.DisabledScope(_body == null || !_clothes.Any(c => c.Enabled && c.Renderer != null)))
            {
                if (GUILayout.Button("調べる", GUILayout.Height(28))) Run();
            }
        }

        void DrawResults()
        {
            EditorGUILayout.Space();
            var shown = _results.Where(r => r.Area >= MinArea).OrderByDescending(r => r.Area).ToList();
            EditorGUILayout.LabelField(shown.Count == 0
                ? $"{_results.Count}姿勢とも {MinArea}cm² 以上の貫通はありません"
                : $"{_results.Count}姿勢のうち {shown.Count}姿勢で貫通しました", EditorStyles.boldLabel);
            foreach (var result in shown)
            {
                using (new EditorGUILayout.VerticalScope(result == _selected ? "SelectionRect" : EditorStyles.helpBox))
                {
                    if (GUILayout.Button($"{result.PoseName}　{result.Area:F1}cm²", EditorStyles.boldLabel)) Select(result);
                    foreach (var part in result.Parts.Where(p => p.Area >= MinArea / 2))
                    {
                        if (GUILayout.Button(part.ToString(), EditorStyles.label)) EditorGUIUtility.PingObject(part.Cloth);
                    }
                }
            }

            if (GUILayout.Button("結果の文章をコピー")) EditorGUIUtility.systemCopyBuffer = ClippingResult.ToText(_results, MinArea);
        }

        void SetAvatar(GameObject avatar)
        {
            Clear();
            _avatar = avatar;
            _body = avatar == null ? null : ClippingChecker.FindBody(avatar);
            _clothes = _body == null
                ? new List<Cloth>()
                : ClippingChecker.FindClothes(avatar, _body).Select(r => new Cloth { Renderer = r, Enabled = true }).ToList();
        }

        void Run()
        {
            Clear();
            var posed = new PosedAvatar(_avatar, _body, _clothes.Where(c => c.Enabled && c.Renderer != null).Select(c => c.Renderer));
            try
            {
                _results = ClippingChecker.Check(posed, CheckPose.All, _ignoreDeletion,
                    (rate, pose) => EditorUtility.DisplayCancelableProgressBar("Costume Clipping Checker", pose, rate));
                _preview = new ClippingPreview(posed, _ignoreDeletion);
                Select(_results.OrderByDescending(r => r.Area).First());
            }
            catch
            {
                if (_preview == null) posed.Dispose();
                Clear();
                throw;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        void Select(ClippingResult result)
        {
            _selected = result;
            _preview.Show(result);
        }

        void Clear()
        {
            _preview?.Dispose();
            _preview = null;
            _results = null;
            _selected = null;
        }
    }
}
