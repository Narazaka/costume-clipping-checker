using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Narazaka.VRChat.CostumeClippingChecker.Editor
{
    /// <summary>
    /// 直立時に服で覆われていた肌が、姿勢を変えたときに服の外へ出て、外から見えるかを判定する。
    /// 判定は肌の点ごとに行い、カメラの位置には依存しない
    /// </summary>
    internal sealed class ClippingDetector : IDisposable
    {
        /// <summary>肌から服までがこの距離以内なら、覆われているとみなす</summary>
        const float CoverDistance = 0.03f;
        /// <summary>肌の下のこの深さまでに服があれば、貫通とみなす</summary>
        const float ClipDepth = 0.02f;
        /// <summary>直立時にこの深さまで服にめり込んでいる肌も、覆われているとみなす</summary>
        const float RestDepth = 0.002f;
        /// <summary>服がこれより浅い所にあるなら、重なっているだけとみなす</summary>
        const float MinClipDepth = 0.0005f;
        const float SkinOffset = 0.0007f;
        const float ViewDistance = 1.2f;
        /// <summary>肌をかすめる方向（約80度より浅い）からの見通しは数えない</summary>
        const float MinViewDot = 0.17f;

        /// <summary>肌の点を見る向き。<see cref="Hit.Views"/> の各ビットに対応する</summary>
        public static readonly Vector3[] ViewDirections = Enumerable.Range(0, 60).Select(i =>
        {
            var y = 1 - (i + 0.5f) / 30f;
            var radius = Mathf.Sqrt(1 - y * y);
            var angle = i * Mathf.PI * (3 - Mathf.Sqrt(5));
            return new Vector3(radius * Mathf.Cos(angle), y, radius * Mathf.Sin(angle));
        }).ToArray();

        public readonly struct Hit
        {
            public readonly int Vertex;
            public readonly int Cloth;
            public readonly int Triangle;
            public readonly float Depth;
            /// <summary>この点が見える向き</summary>
            public readonly ulong Views;

            public Hit(int vertex, int cloth, int triangle, float depth, ulong views)
            {
                Vertex = vertex;
                Cloth = cloth;
                Triangle = triangle;
                Depth = depth;
                Views = views;
            }
        }

        readonly float _unit;
        readonly Solid _body;
        readonly Solid[] _clothes;
        readonly bool _queriesHitBackfaces;
        /// <summary>服に覆われている肌の点と、それを覆う服</summary>
        (int vertex, int[] clothes)[] _covered = Array.Empty<(int, int[])>();
        HashSet<int> _clippedAtRest;

        /// <param name="unit">距離の基準。体の高さ1mのときに1</param>
        public ClippingDetector(Scene scene, int[] bodyTriangles, IEnumerable<int[]> clothTriangles, float unit)
        {
            _unit = unit;
            _queriesHitBackfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            _body = new Solid(scene, bodyTriangles);
            _clothes = clothTriangles.Select(t => new Solid(scene, t)).ToArray();
        }

        /// <summary>服に覆われている肌を記録する</summary>
        public void SetCovered(Vector3[] vertices, Vector3[] normals, IReadOnlyList<Vector3[]> clothes, bool[] ignored)
        {
            Place(vertices, clothes);
            _covered = Enumerable.Range(0, vertices.Length).Where(i => !ignored[i]).Select(i => (i, clothes:
                Enumerable.Range(0, _clothes.Length).Where(c => _clothes[c].Collider.Raycast(
                    Ray(vertices[i], normals[i], -RestDepth), out _, (CoverDistance + RestDepth) * _unit)).ToArray()))
                .Where(x => x.clothes.Length > 0).ToArray();
            _clippedAtRest = null;
        }

        /// <summary>直立時からの貫通を返す。以降の <see cref="Detect"/> ではこの点を数えない</summary>
        public List<Hit> DetectRest(Vector3[] vertices, Vector3[] normals, IReadOnlyList<Vector3[]> clothes)
        {
            _clippedAtRest = null;
            var hits = Detect(vertices, normals, clothes);
            _clippedAtRest = hits.Select(h => h.Vertex).ToHashSet();
            return hits;
        }

        public List<Hit> Detect(Vector3[] vertices, Vector3[] normals, IReadOnlyList<Vector3[]> clothes)
        {
            Place(vertices, clothes);
            var hits = new List<Hit>();
            foreach (var (vertex, covers) in _covered)
            {
                var (position, normal) = (vertices[vertex], normals[vertex]);
                if (_clippedAtRest?.Contains(vertex) == true) continue;
                if (CastClothes(position, normal, CoverDistance)) continue;
                Hit? nearest = null;
                foreach (var cloth in covers)
                {
                    if (_clothes[cloth].Collider.Raycast(Ray(position, -normal, 0), out var hit, ClipDepth * _unit) &&
                        !(nearest?.Depth <= hit.distance))
                    {
                        nearest = new Hit(vertex, cloth, hit.triangleIndex, hit.distance, 0);
                    }
                }

                if (!(nearest?.Depth >= MinClipDepth * _unit)) continue;
                var views = Views(position, normal);
                if (views != 0) hits.Add(new Hit(vertex, nearest.Value.Cloth, nearest.Value.Triangle, nearest.Value.Depth, views));
            }

            return hits;
        }

        public void Dispose()
        {
            Physics.queriesHitBackfaces = _queriesHitBackfaces;
            foreach (var solid in _clothes.Append(_body)) solid.Dispose();
        }

        ulong Views(Vector3 position, Vector3 normal)
        {
            var skin = position + normal * (SkinOffset * _unit);
            var views = 0ul;
            for (var i = 0; i < ViewDirections.Length; i++)
            {
                var direction = ViewDirections[i];
                if (Vector3.Dot(direction, normal) > MinViewDot &&
                    !_body.Collider.Raycast(Ray(skin, direction, 0), out _, ViewDistance * _unit) &&
                    !CastClothes(position, direction, ViewDistance)) views |= 1ul << i;
            }

            return views;
        }

        Ray Ray(Vector3 position, Vector3 direction, float offset) =>
            new Ray(position + direction * (offset * _unit), direction);

        bool CastClothes(Vector3 position, Vector3 direction, float distance) =>
            _clothes.Any(c => c.Collider.Raycast(Ray(position, direction, 0), out _, distance * _unit));

        void Place(Vector3[] vertices, IReadOnlyList<Vector3[]> clothes)
        {
            _body.Set(vertices);
            for (var i = 0; i < _clothes.Length; i++) _clothes[i].Set(clothes[i]);
            Physics.SyncTransforms();
        }

        sealed class Solid : IDisposable
        {
            public readonly MeshCollider Collider;
            readonly Mesh _mesh = new Mesh { indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            readonly int[] _triangles;

            public Solid(Scene scene, int[] triangles)
            {
                _triangles = triangles;
                var gameObject = new GameObject("Solid") { hideFlags = HideFlags.HideAndDontSave };
                SceneManager.MoveGameObjectToScene(gameObject, scene);
                Collider = gameObject.AddComponent<MeshCollider>();
            }

            public void Set(Vector3[] vertices)
            {
                Collider.sharedMesh = null;
                _mesh.Clear();
                _mesh.vertices = vertices;
                _mesh.triangles = _triangles;
                Collider.sharedMesh = _mesh;
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Collider.gameObject);
                UnityEngine.Object.DestroyImmediate(_mesh);
            }
        }
    }
}
