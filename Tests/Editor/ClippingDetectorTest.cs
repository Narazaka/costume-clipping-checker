using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Narazaka.VRChat.CostumeClippingChecker.Editor.Tests
{
    public class ClippingDetectorTest
    {
        const int Rings = 11;
        const int Sides = 24;

        Scene _scene;

        [SetUp]
        public void SetUp() => _scene = EditorSceneManager.NewPreviewScene();

        [TearDown]
        public void TearDown() => EditorSceneManager.ClosePreviewScene(_scene);

        [Test]
        public void ClothOutsideTheSkin_DoesNotClip()
        {
            Assert.That(Detect(Cloth(0.06f), Cloth(0.055f)), Is.Empty);
        }

        [Test]
        public void ClothUnderTheSkin_Clips()
        {
            var hits = Detect(Cloth(0.06f), Cloth(0.045f));

            Assert.That(hits.Select(h => h.Vertex).Distinct().Count(), Is.EqualTo(Rings * Sides));
            Assert.That(hits.Max(h => h.Depth), Is.EqualTo(0.005f).Within(0.001f));
        }

        [Test]
        public void SkinHiddenByAnotherCloth_DoesNotClip()
        {
            using var detector = new ClippingDetector(_scene, Triangles(), new[] { Triangles(), Triangles() }, 1);
            detector.SetCovered(Tube(0.05f), Normals(), new[] { Cloth(0.06f), Cloth(0.065f) }, new bool[Rings * Sides]);

            Assert.That(detector.Detect(Tube(0.05f), Normals(), new[] { Cloth(0.045f), Cloth(0.065f) }), Is.Empty);
        }

        [Test]
        public void ClothThatDidNotCoverTheSkin_DoesNotClip()
        {
            using var detector = new ClippingDetector(_scene, Triangles(), new[] { Triangles(), Triangles() }, 1);
            detector.SetCovered(Tube(0.05f), Normals(), new[] { Cloth(0.06f), Cloth(0.15f) }, new bool[Rings * Sides]);

            Assert.That(detector.Detect(Tube(0.05f), Normals(), new[] { Cloth(0.15f), Cloth(0.045f) }), Is.Empty);
        }

        [Test]
        public void ClothOnTheSkin_DoesNotClip()
        {
            Assert.That(Detect(Cloth(0.06f), Tube(0.0498f, 1.1f)), Is.Empty);
        }

        [Test]
        public void SkinHiddenByTheBody_DoesNotClip()
        {
            // 体の外側をもう1枚の体の面で囲み、曲げた関節の内側のように外から見えなくする
            var triangles = Triangles().Concat(Triangles().Select(i => i + Rings * Sides)).ToArray();
            Vector3[] Body(float outer) => Tube(0.05f).Concat(Tube(outer, 3)).ToArray();
            var normals = Normals().Concat(Normals()).ToArray();
            var ignored = Enumerable.Range(0, normals.Length).Select(i => i >= Rings * Sides).ToArray();
            using var detector = new ClippingDetector(_scene, triangles, new[] { Triangles() }, 1);
            detector.SetCovered(Body(0.5f), normals, new[] { Cloth(0.06f) }, ignored);

            Assert.That(detector.Detect(Body(0.5f), normals, new[] { Cloth(0.045f) }), Is.Not.Empty);
            Assert.That(detector.Detect(Body(0.1f), normals, new[] { Cloth(0.045f) }).Select(h => h.Vertex / Sides).Where(r => r > 2 && r < Rings - 3), Is.Empty);
        }

        [Test]
        public void SkinHiddenByClothTouchingIt_DoesNotClip()
        {
            using var detector = new ClippingDetector(_scene, Triangles(), new[] { Triangles(), Triangles() }, 1);
            detector.SetCovered(Tube(0.05f), Normals(), new[] { Cloth(0.06f), Cloth(0.065f) }, new bool[Rings * Sides]);

            Assert.That(detector.Detect(Tube(0.05f), Normals(), new[] { Cloth(0.045f), Cloth(0.0506f) }), Is.Empty);
        }

        [Test]
        public void Views_ContainOnlyDirectionsThatSeeTheSkin()
        {
            foreach (var hit in Detect(Cloth(0.06f), Cloth(0.045f)))
            {
                var seen = ClippingDetector.ViewDirections.Where((_, i) => (hit.Views >> i & 1) != 0).ToArray();
                Assert.That(seen, Is.Not.Empty);
                Assert.That(seen.Min(d => Vector3.Dot(d, Normals()[hit.Vertex])), Is.GreaterThan(0));
            }
        }

        [Test]
        public void SkinNotCoveredAtRest_DoesNotClip()
        {
            Assert.That(Detect(Cloth(0.15f), Cloth(0.045f)), Is.Empty);
        }

        [Test]
        public void IgnoredSkin_DoesNotClip()
        {
            using var detector = new ClippingDetector(_scene, Triangles(), new[] { Triangles() }, 1);
            detector.SetCovered(Tube(0.05f), Normals(), new[] { Cloth(0.06f) }, Enumerable.Repeat(true, Rings * Sides).ToArray());

            Assert.That(detector.Detect(Tube(0.05f), Normals(), new[] { Cloth(0.045f) }), Is.Empty);
        }

        [Test]
        public void SkinClippedAtRest_IsNotCountedAgain()
        {
            using var detector = new ClippingDetector(_scene, Triangles(), new[] { Triangles() }, 1);
            var slightlyInside = new[] { Cloth(0.049f) };
            detector.SetCovered(Tube(0.05f), Normals(), slightlyInside, new bool[Rings * Sides]);

            Assert.That(detector.DetectRest(Tube(0.05f), Normals(), slightlyInside), Is.Not.Empty);
            Assert.That(detector.Detect(Tube(0.05f), Normals(), slightlyInside), Is.Empty);
        }

        [Test]
        public void Dispose_RestoresPhysicsSetting()
        {
            var before = Physics.queriesHitBackfaces;
            new ClippingDetector(_scene, Triangles(), new[] { Triangles() }, 1).Dispose();
            Assert.That(Physics.queriesHitBackfaces, Is.EqualTo(before));
        }

        List<ClippingDetector.Hit> Detect(Vector3[] clothAtRest, Vector3[] cloth)
        {
            using var detector = new ClippingDetector(_scene, Triangles(), new[] { Triangles() }, 1);
            detector.SetCovered(Tube(0.05f), Normals(), new[] { clothAtRest }, new bool[Rings * Sides]);
            return detector.Detect(Tube(0.05f), Normals(), new[] { cloth });
        }

        static Vector3[] Tube(float radius, float length = 1) => Normals().Select((n, i) =>
            n * radius + Vector3.up * ((i / Sides / (Rings - 1f) - 0.5f) * 0.5f * length)).ToArray();

        /// <summary>体の筒より少し長く、頂点が重ならないように回した筒</summary>
        static Vector3[] Cloth(float radius) => Tube(radius, 1.1f).Select(v => Quaternion.Euler(0, 4, 0) * v).ToArray();

        static Vector3[] Normals() => Enumerable.Range(0, Rings * Sides).Select(i =>
        {
            var angle = i % Sides * 2 * Mathf.PI / Sides;
            return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        }).ToArray();

        static int[] Triangles() => Enumerable.Range(0, (Rings - 1) * Sides).SelectMany(i =>
        {
            var next = i / Sides * Sides + (i + 1) % Sides;
            return new[] { i, i + Sides, next, next, i + Sides, next + Sides };
        }).ToArray();
    }
}
