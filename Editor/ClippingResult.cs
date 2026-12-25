using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Narazaka.VRChat.CostumeClippingChecker.Editor
{
    /// <summary>1つの姿勢で貫通した所</summary>
    public sealed class ClippingResult
    {
        /// <summary>null なら直立</summary>
        public CheckPose Pose { get; internal set; }
        public string PoseName => Pose == null ? "直立" : Pose.Name;
        /// <summary>貫通した肌の面積（cm²）</summary>
        public float Area => Parts.Sum(p => p.Area);
        /// <summary>服ごとの内訳。面積の大きい順</summary>
        public IReadOnlyList<ClippingPart> Parts { get; internal set; }

        /// <summary>結果を文章にする。minArea（cm²）に満たない姿勢は数だけを書く</summary>
        public static string ToText(IEnumerable<ClippingResult> results, float minArea = 1)
        {
            var text = new StringBuilder();
            var all = results.ToList();
            var shown = all.Where(r => r.Area >= minArea).ToList();
            foreach (var result in shown.OrderByDescending(r => r.Area))
            {
                text.AppendLine($"{result.PoseName}: {result.Area:F1}cm² " + string.Join(", ",
                    result.Parts.Where(p => p.Area >= minArea / 2).Select(p => p.ToString())));
            }

            if (shown.Count == 0) text.AppendLine($"{all.Count}姿勢とも {minArea}cm² 以上の貫通はありません");
            else if (shown.Count < all.Count) text.AppendLine($"ほか{all.Count - shown.Count}姿勢は {minArea}cm² 未満");
            return text.ToString();
        }
    }

    /// <summary>1つの服を貫通した所</summary>
    public sealed class ClippingPart
    {
        public SkinnedMeshRenderer Cloth { get; internal set; }
        /// <summary>貫通した肌が、いちばんよく見える向きから見える面積（cm²）</summary>
        public float Area { get; internal set; }
        /// <summary>いちばんよく見える向き（体から見る側へ）</summary>
        public Vector3 View { get; internal set; }
        /// <summary>肌から服までの深さの最大（mm）</summary>
        public float Depth { get; internal set; }
        /// <summary>貫通した肌のいちばん多い部位</summary>
        public HumanBodyBones Bone { get; internal set; }
        /// <summary>主に PhysBone で揺れる所か。実際の見え方は揺れ方で変わる</summary>
        public bool Sways { get; internal set; }
        internal int[] Vertices { get; set; }

        public override string ToString() =>
            $"{Cloth.name} {Area:F1}cm²（{BoneName(Bone)}、深さ{Depth:F0}mm{(Sways ? "、揺れ物" : "")}）";

        static readonly (string key, string name)[] BoneNames =
        {
            ("UpperLeg", "太もも"), ("LowerLeg", "すね"), ("Foot", "足"), ("Toes", "つま先"), ("Shoulder", "肩"),
            ("UpperArm", "上腕"), ("LowerArm", "前腕"), ("Hand", "手"), ("Thumb", "指"), ("Index", "指"), ("Middle", "指"),
            ("Ring", "指"), ("Little", "指"), ("Hips", "腰"), ("Spine", "腹"), ("Chest", "胸"), ("Neck", "首"), ("Head", "頭"),
        };

        static string BoneName(HumanBodyBones bone)
        {
            var name = bone.ToString();
            var side = name.StartsWith("Left") ? "左" : name.StartsWith("Right") ? "右" : "";
            var known = BoneNames.FirstOrDefault(b => name.Contains(b.key)).name;
            return known == null ? "体" : side + known;
        }
    }
}
