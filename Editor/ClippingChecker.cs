using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace Narazaka.VRChat.CostumeClippingChecker.Editor
{
    public static class ClippingChecker
    {
        /// <summary>
        /// 姿勢ごとに、体が服を突き抜ける所を調べる。最初の要素は直立で、ほかの姿勢には直立時からの貫通を含めない
        /// </summary>
        /// <param name="ignoreDeletion">Shape Changer が削除する肌も、残っているものとして調べる</param>
        /// <param name="progress">進み具合（0〜1）と姿勢の名前を受け取り、中止するなら true を返す</param>
        public static List<ClippingResult> Check(GameObject avatar, SkinnedMeshRenderer body,
            IEnumerable<SkinnedMeshRenderer> clothes, IEnumerable<CheckPose> poses = null, bool ignoreDeletion = false,
            Func<float, string, bool> progress = null)
        {
            using var posed = new PosedAvatar(avatar, body, clothes);
            return Check(posed, poses ?? CheckPose.All, ignoreDeletion, progress);
        }

        internal static List<ClippingResult> Check(PosedAvatar avatar, IEnumerable<CheckPose> poses, bool ignoreDeletion,
            Func<float, string, bool> progress)
        {
            var (vertices, normals) = avatar.Bake(avatar.Body);
            var bodyTriangles = avatar.Triangles[avatar.Body];
            var areas = VertexAreas(vertices, bodyTriangles);
            var unit = vertices.Max(v => v.y) - vertices.Min(v => v.y);
            using var detector = new ClippingDetector(avatar.Scene, bodyTriangles,
                avatar.Clothes.Select(c => avatar.Triangles[c]), unit);
            detector.SetCovered(vertices, normals, BakeClothes(),
                ignoreDeletion ? new bool[vertices.Length] : avatar.Deleted);

            avatar.SetPose(null);
            (vertices, normals) = avatar.Bake(avatar.Body);
            var results = new List<ClippingResult> { Summarize(null, detector.DetectRest(vertices, normals, BakeClothes())) };
            var list = poses.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                if (progress?.Invoke((float)i / list.Count, list[i].Name) == true) break;
                avatar.SetPose(list[i]);
                (vertices, normals) = avatar.Bake(avatar.Body);
                results.Add(Summarize(list[i], detector.Detect(vertices, normals, BakeClothes())));
            }

            return results;

            Vector3[][] BakeClothes() => avatar.Clothes.Select(c => avatar.Bake(c).vertices).ToArray();

            // いちばんよく見える向きと、そこから見える面積
            (Vector3 direction, float area) BestView(IEnumerable<ClippingDetector.Hit> hits) => ClippingDetector.ViewDirections.Select((d, i) =>
                (d, hits.Where(h => (h.Views >> i & 1) != 0).Sum(h => areas[h.Vertex] * Vector3.Dot(normals[h.Vertex], d))))
                .Aggregate((a, b) => b.Item2 > a.Item2 ? b : a);

            ClippingResult Summarize(CheckPose pose, List<ClippingDetector.Hit> hits) => new ClippingResult
            {
                Pose = pose,
                Parts = hits.GroupBy(h => h.Cloth).Select(g => (g, view: BestView(g))).Select(x => new ClippingPart
                {
                    Cloth = avatar.SourceClothes[x.g.Key],
                    Area = x.view.area * 1e4f,
                    View = x.view.direction,
                    Depth = x.g.Max(h => h.Depth) * 1e3f,
                    Bone = x.g.GroupBy(h => avatar.BoneOf(h.Vertex)).OrderByDescending(b => b.Count()).First().Key,
                    Sways = x.g.Count(h => avatar.IsSwaying(h.Cloth, h.Triangle)) * 2 > x.g.Count(),
                    Vertices = x.g.Select(h => h.Vertex).ToArray(),
                }).OrderByDescending(p => p.Area).ToList(),
            };
        }

        /// <summary>アバター自身の Humanoid の骨をいちばん多く使うメッシュを、体とみなす</summary>
        public static SkinnedMeshRenderer FindBody(GameObject avatar)
        {
            var animator = avatar.GetComponent<Animator>();
            if (animator == null || !animator.isHuman) return null;
            var bones = Enumerable.Range(0, (int)HumanBodyBones.LastBone)
                .Select(i => animator.GetBoneTransform((HumanBodyBones)i)).Where(t => t != null).ToHashSet();
            return Renderers(avatar).OrderByDescending(r => r.bones.Distinct().Count(bones.Contains))
                .ThenByDescending(r => r.sharedMesh.vertexCount).FirstOrDefault();
        }

        /// <summary>
        /// 調べる服の候補。Modular Avatar で着せる服があればその中のメッシュ、無ければ体以外のメッシュから、頭に付く物を除く
        /// </summary>
        public static List<SkinnedMeshRenderer> FindClothes(GameObject avatar, SkinnedMeshRenderer body)
        {
            var all = Renderers(avatar).Where(r => r != body && r.name != body.name && !IsOnHead(r)).ToList();
            var outfits = avatar.GetComponentsInChildren<ModularAvatarMergeArmature>(true)
                .Select(m => m.transform).Select(t =>
                {
                    while (t.parent != null && t.parent != avatar.transform) t = t.parent;
                    return t;
                }).Distinct().ToList();
            var worn = all.Where(r => outfits.Any(r.transform.IsChildOf)).ToList();
            return worn.Count > 0 ? worn : all;
        }

        static IEnumerable<SkinnedMeshRenderer> Renderers(GameObject avatar) =>
            avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r =>
                r.enabled && r.sharedMesh != null && IsIncluded(r.transform, avatar.transform));

        static bool IsIncluded(Transform transform, Transform root)
        {
            for (; transform != root; transform = transform.parent)
            {
                if (!transform.gameObject.activeSelf || transform.CompareTag("EditorOnly")) return false;
            }

            return true;
        }

        static bool IsOnHead(SkinnedMeshRenderer renderer)
        {
            var bones = renderer.bones;
            var onHead = bones.Select(IsUnderHead).ToArray();
            var weights = renderer.sharedMesh.boneWeights;
            return weights.Length > 0 && weights.Count(w => onHead[w.boneIndex0]) > weights.Length * 0.9f;

            static bool IsUnderHead(Transform bone)
            {
                for (; bone != null; bone = bone.parent)
                {
                    if (string.Equals(bone.name, "Head", StringComparison.OrdinalIgnoreCase)) return true;
                }

                return false;
            }
        }

        static float[] VertexAreas(Vector3[] vertices, int[] triangles)
        {
            var areas = new float[vertices.Length];
            for (var i = 0; i < triangles.Length; i += 3)
            {
                var (a, b, c) = (triangles[i], triangles[i + 1], triangles[i + 2]);
                var third = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).magnitude / 6;
                areas[a] += third;
                areas[b] += third;
                areas[c] += third;
            }

            return areas;
        }
    }
}
