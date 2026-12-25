using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.Dynamics;

namespace Narazaka.VRChat.CostumeClippingChecker.Editor
{
    /// <summary>
    /// アバターの複製を専用のシーンに置き、ビルド後と同じように服の骨を体の骨へ付けて、姿勢を取らせる。
    /// 元のアバターは変更しない
    /// </summary>
    internal sealed class PosedAvatar : IDisposable
    {
        public Scene Scene { get; }
        public SkinnedMeshRenderer Body { get; }
        public IReadOnlyList<SkinnedMeshRenderer> Clothes { get; }
        /// <summary><see cref="Clothes"/> と同じ順の、元のアバターのメッシュ</summary>
        public IReadOnlyList<SkinnedMeshRenderer> SourceClothes { get; }
        /// <summary>Shape Changer が削除する肌の点</summary>
        public bool[] Deleted { get; }

        public IReadOnlyDictionary<SkinnedMeshRenderer, int[]> Triangles { get; }

        readonly GameObject _root;
        readonly HumanPoseHandler _poseHandler;
        readonly HumanPose _rest;
        readonly HashSet<Transform> _swaying;
        readonly Dictionary<Transform, HumanBodyBones> _humanBones;
        readonly Mesh _baked = new Mesh { hideFlags = HideFlags.HideAndDontSave };

        public PosedAvatar(GameObject avatar, SkinnedMeshRenderer body, IEnumerable<SkinnedMeshRenderer> clothes)
        {
            SourceClothes = clothes.ToArray();
            Scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var holder = new GameObject("Holder");
                holder.SetActive(false);
                SceneManager.MoveGameObjectToScene(holder, Scene);
                _root = UnityEngine.Object.Instantiate(avatar, holder.transform);
                foreach (var behaviour in _root.GetComponentsInChildren<Behaviour>(true)) behaviour.enabled = false;
                foreach (var collider in _root.GetComponentsInChildren<Collider>(true)) collider.enabled = false;

                Body = Counterpart(body);
                Clothes = SourceClothes.Select(Counterpart).ToArray();
                Triangles = Clothes.Append(Body).ToDictionary(r => r, r => r.sharedMesh.triangles);
                Deleted = ApplyShapeChangers();
                _swaying = _root.GetComponentsInChildren<VRCPhysBoneBase>(true)
                    .Select(b => b.rootTransform == null ? b.transform : b.rootTransform)
                    .SelectMany(t => t.GetComponentsInChildren<Transform>(true).Where(c => c != t)).ToHashSet();
                AttachClothes();

                _root.transform.SetParent(null, false);
                _root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                _root.SetActive(true);
                foreach (var renderer in Clothes.Append(Body)) renderer.forceMatrixRecalculationPerRender = true;

                var animator = _root.GetComponent<Animator>();
                _humanBones = Enumerable.Range(0, (int)HumanBodyBones.LastBone).Select(i => (HumanBodyBones)i)
                    .Select(b => (bone: b, transform: animator.GetBoneTransform(b)))
                    .Where(x => x.transform != null).ToDictionary(x => x.transform, x => x.bone);
                _poseHandler = new HumanPoseHandler(animator.avatar, _root.transform);
                _poseHandler.GetHumanPose(ref _rest);
            }
            catch
            {
                Dispose();
                throw;
            }

            SkinnedMeshRenderer Counterpart(SkinnedMeshRenderer renderer)
            {
                var path = new Stack<int>();
                for (var t = renderer.transform; t != avatar.transform; t = t.parent) path.Push(t.GetSiblingIndex());
                return path.Aggregate(_root.transform, (t, i) => t.GetChild(i)).GetComponent<SkinnedMeshRenderer>();
            }
        }

        public void SetPose(CheckPose pose)
        {
            var human = new HumanPose
            {
                bodyPosition = _rest.bodyPosition,
                bodyRotation = _rest.bodyRotation,
                muscles = pose == null ? (float[])_rest.muscles.Clone() : pose.Apply(_rest.muscles),
            };
            _poseHandler.SetHumanPose(ref human);
        }

        public (Vector3[] vertices, Vector3[] normals) Bake(SkinnedMeshRenderer renderer)
        {
            renderer.BakeMesh(_baked, true);
            var matrix = renderer.transform.localToWorldMatrix;
            var vertices = _baked.vertices;
            var normals = _baked.normals;
            for (var i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
            for (var i = 0; i < normals.Length; i++) normals[i] = matrix.MultiplyVector(normals[i]).normalized;
            return (vertices, normals);
        }

        /// <summary>肌の点が付いている、いちばん近い Humanoid の骨</summary>
        public HumanBodyBones BoneOf(int bodyVertex)
        {
            var bone = DominantBone(Body, bodyVertex);
            for (; bone != null; bone = bone.parent)
            {
                if (_humanBones.TryGetValue(bone, out var human)) return human;
            }

            return HumanBodyBones.LastBone;
        }

        /// <summary>PhysBone で揺れる骨に付いた面か</summary>
        public bool IsSwaying(int cloth, int triangle)
        {
            var renderer = Clothes[cloth];
            return _swaying.Contains(DominantBone(renderer, Triangles[renderer][triangle * 3]));
        }

        public void Dispose()
        {
            _poseHandler?.Dispose();
            UnityEngine.Object.DestroyImmediate(_baked);
            EditorSceneManager.ClosePreviewScene(Scene);
        }

        readonly Dictionary<SkinnedMeshRenderer, (BoneWeight[] weights, Transform[] bones)> _weights =
            new Dictionary<SkinnedMeshRenderer, (BoneWeight[], Transform[])>();

        Transform DominantBone(SkinnedMeshRenderer renderer, int vertex)
        {
            if (!_weights.TryGetValue(renderer, out var data))
            {
                _weights[renderer] = data = (renderer.sharedMesh.boneWeights, renderer.bones);
            }

            return vertex < data.weights.Length ? data.bones[data.weights[vertex].boneIndex0] : null;
        }

        bool IsActive(Component component)
        {
            for (var t = component.transform; t != _root.transform; t = t.parent)
            {
                if (!t.gameObject.activeSelf) return false;
            }

            return true;
        }

        bool[] ApplyShapeChangers()
        {
            var deleted = new bool[Body.sharedMesh.vertexCount];
            foreach (var changer in _root.GetComponentsInChildren<ModularAvatarShapeChanger>(true).Where(IsActive))
            foreach (var shape in changer.Shapes)
            {
                var target = shape.Object?.Get(changer);
                var renderer = target == null ? null : target.GetComponent<SkinnedMeshRenderer>();
                var index = renderer == null || renderer.sharedMesh == null
                    ? -1
                    : renderer.sharedMesh.GetBlendShapeIndex(shape.ShapeName);
                if (index < 0) continue;
                if (shape.ChangeType == ShapeChangeType.Set) SetShape(renderer, shape.ShapeName, shape.Value);
                else if (renderer == Body) MarkMoved(Body.sharedMesh, index, deleted);
            }

            return deleted;
        }

        void SetShape(SkinnedMeshRenderer renderer, string name, float value)
        {
            renderer.SetBlendShapeWeight(renderer.sharedMesh.GetBlendShapeIndex(name), value);
            foreach (var sync in _root.GetComponentsInChildren<ModularAvatarBlendshapeSync>(true))
            foreach (var binding in sync.Bindings.Where(b => b.Blendshape == name))
            {
                if (binding.ReferenceMesh?.Get(sync) != renderer.gameObject) continue;
                var follower = sync.GetComponent<SkinnedMeshRenderer>();
                if (follower == null || follower.sharedMesh == null) continue;
                var index = follower.sharedMesh.GetBlendShapeIndex(
                    string.IsNullOrEmpty(binding.LocalBlendshape) ? binding.Blendshape : binding.LocalBlendshape);
                if (index >= 0) follower.SetBlendShapeWeight(index, value);
            }
        }

        static void MarkMoved(Mesh mesh, int shape, bool[] marks)
        {
            var delta = new Vector3[mesh.vertexCount];
            mesh.GetBlendShapeFrameVertices(shape, mesh.GetBlendShapeFrameCount(shape) - 1, delta, null, null);
            for (var i = 0; i < delta.Length; i++) marks[i] |= delta[i].sqrMagnitude > 1e-8f;
        }

        void AttachClothes()
        {
            var bones = _root.GetComponentsInChildren<ModularAvatarMergeArmature>(true)
                .Where(m => m.mergeTargetObject != null).SelectMany(m => m.GetBonesMapping()).ToList();
            foreach (var proxy in _root.GetComponentsInChildren<ModularAvatarBoneProxy>(true))
            {
                var target = proxy.target;
                if (target == null) continue;
                var mode = proxy.attachmentMode;
                var keepsPosition = mode == BoneProxyAttachmentMode.AsChildKeepWorldPose || mode == BoneProxyAttachmentMode.AsChildKeepPosition;
                var keepsRotation = mode == BoneProxyAttachmentMode.AsChildKeepWorldPose || mode == BoneProxyAttachmentMode.AsChildKeepRotation;
                if (!keepsPosition) proxy.transform.position = target.position;
                if (!keepsRotation) proxy.transform.rotation = target.rotation;
                proxy.transform.SetParent(target, true);
            }

            foreach (var (bone, clothBone) in bones) clothBone.SetParent(bone, true);
        }
    }
}
