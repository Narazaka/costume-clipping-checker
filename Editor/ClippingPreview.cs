using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Narazaka.VRChat.CostumeClippingChecker.Editor
{
    /// <summary>姿勢を取らせたアバターと、貫通した所の印を描く</summary>
    internal sealed class ClippingPreview : IDisposable
    {
        readonly PosedAvatar _avatar;
        readonly Camera _camera;
        readonly Light _light;
        readonly Mesh _marker = new Mesh { indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
        readonly Mesh _visibleBody;
        readonly Material _markerMaterial;
        RenderTexture _texture;
        Vector3 _center;
        float _yaw;
        float _pitch;
        float _size;
        bool _dirty = true;

        public ClippingPreview(PosedAvatar avatar, bool showDeleted)
        {
            _avatar = avatar;
            _camera = Create("Camera").AddComponent<Camera>();
            _camera.enabled = false;
            _camera.scene = avatar.Scene;
            _camera.orthographic = true;
            _camera.nearClipPlane = 0.01f;
            _camera.farClipPlane = 20;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.32f, 0.36f, 0.4f);
            _light = Create("Light").AddComponent<Light>();
            _light.type = LightType.Directional;

            _markerMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 5000 };
            _markerMaterial.SetInt("_ZTest", (int)CompareFunction.Always);
            _markerMaterial.SetInt("_ZWrite", 0);
            _markerMaterial.SetInt("_Cull", (int)CullMode.Off);
            var marker = Create("Marker");
            marker.AddComponent<MeshFilter>().sharedMesh = _marker;
            marker.AddComponent<MeshRenderer>().sharedMaterial = _markerMaterial;

            if (!showDeleted && avatar.Deleted.Any(d => d)) avatar.Body.sharedMesh = _visibleBody = WithoutDeleted();
        }

        public void Show(ClippingResult result)
        {
            _avatar.SetPose(result.Pose);
            var (vertices, normals) = _avatar.Bake(_avatar.Body);
            var clipped = result.Parts.SelectMany(p => p.Vertices).ToHashSet();
            var triangles = _avatar.Triangles[_avatar.Body];
            var marked = new List<int>();
            for (var i = 0; i < triangles.Length; i += 3)
            {
                if (!clipped.Contains(triangles[i]) && !clipped.Contains(triangles[i + 1]) && !clipped.Contains(triangles[i + 2])) continue;
                marked.AddRange(new[] { triangles[i], triangles[i + 1], triangles[i + 2] });
            }

            _marker.Clear();
            _marker.vertices = vertices;
            _marker.colors = Enumerable.Repeat(new Color(1, 0.1f, 0.1f, 0.75f), vertices.Length).ToArray();
            _marker.triangles = marked.ToArray();

            var min = vertices.Aggregate(Vector3.Min);
            var max = vertices.Aggregate(Vector3.Max);
            _center = (min + max) / 2;
            _size = (max - min).magnitude / 2;
            (_yaw, _pitch) = (0, 0);
            if (result.Parts.Count > 0)
            {
                var largest = result.Parts[0].Vertices;
                var center = largest.Aggregate(Vector3.zero, (sum, i) => sum + vertices[i]) / largest.Length;
                var nearest = largest.OrderBy(i => (vertices[i] - center).sqrMagnitude).First();
                _center = vertices[nearest];
                _size *= 0.35f;
                var normal = normals[nearest];
                _yaw = Mathf.Atan2(normal.x, normal.z) * Mathf.Rad2Deg;
                _pitch = Mathf.Clamp(Mathf.Asin(normal.y) * Mathf.Rad2Deg, -60, 60);
            }

            _dirty = true;
        }

        /// <summary>描く。ドラッグで回転、ホイールで拡大縮小</summary>
        public void Draw(Rect rect)
        {
            var current = Event.current;
            if (rect.Contains(current.mousePosition) && current.type == EventType.MouseDrag)
            {
                _yaw -= current.delta.x;
                _pitch = Mathf.Clamp(_pitch + current.delta.y, -89, 89);
                _dirty = true;
                current.Use();
            }
            else if (rect.Contains(current.mousePosition) && current.type == EventType.ScrollWheel)
            {
                _size = Mathf.Clamp(_size * Mathf.Pow(1.05f, current.delta.y), 0.01f, 10);
                _dirty = true;
                current.Use();
            }

            if (current.type != EventType.Repaint || rect.width < 1 || rect.height < 1) return;
            var scale = UnityEditor.EditorGUIUtility.pixelsPerPoint;
            var (width, height) = (Mathf.CeilToInt(rect.width * scale), Mathf.CeilToInt(rect.height * scale));
            if (_texture == null || _texture.width != width || _texture.height != height)
            {
                UnityEngine.Object.DestroyImmediate(_texture);
                _texture = new RenderTexture(width, height, 24) { antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave };
                _dirty = true;
            }

            if (_dirty)
            {
                Render();
                _dirty = false;
            }

            GUI.DrawTexture(rect, _texture);
        }

        void Render()
        {
            var direction = Quaternion.Euler(-_pitch, _yaw, 0) * Vector3.forward;
            _camera.transform.position = _center + direction * 5;
            _camera.transform.LookAt(_center);
            _camera.orthographicSize = _size;
            _light.transform.rotation = _camera.transform.rotation * Quaternion.Euler(25, 20, 0);
            _camera.targetTexture = _texture;
            _camera.Render();
            _camera.targetTexture = null;
        }

        public void Dispose()
        {
            _avatar.Dispose();
            foreach (var resource in new UnityEngine.Object[] { _marker, _visibleBody, _markerMaterial, _texture })
            {
                UnityEngine.Object.DestroyImmediate(resource);
            }
        }

        GameObject Create(string name)
        {
            var gameObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(gameObject, _avatar.Scene);
            return gameObject;
        }

        Mesh WithoutDeleted()
        {
            var mesh = UnityEngine.Object.Instantiate(_avatar.Body.sharedMesh);
            mesh.hideFlags = HideFlags.HideAndDontSave;
            for (var i = 0; i < mesh.subMeshCount; i++)
            {
                mesh.SetTriangles(mesh.GetTriangles(i).Select((vertex, index) => (vertex, index))
                    .GroupBy(x => x.index / 3, x => x.vertex)
                    .Where(t => !t.All(v => _avatar.Deleted[v])).SelectMany(t => t).ToArray(), i);
            }

            return mesh;
        }
    }
}
