using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Narazaka.VRChat.CostumeClippingChecker.Editor
{
    /// <summary>
    /// 調べる姿勢。値は HumanPose の muscle で、書いていない関節は元の姿勢のまま。
    /// 名前から Left / Right を省くと左右両方に効く
    /// </summary>
    public sealed class CheckPose
    {
        public string Name { get; }
        public IReadOnlyDictionary<string, float> Muscles { get; }

        public CheckPose(string name, params (string muscle, float value)[] muscles)
        {
            Name = name;
            Muscles = muscles.ToDictionary(m => m.muscle, m => m.value);
        }

        /// <summary>値を書いた関節だけを変えた muscle を返す</summary>
        public float[] Apply(float[] rest)
        {
            var result = (float[])rest.Clone();
            for (var i = 0; i < result.Length; i++)
            {
                var name = HumanTrait.MuscleName[i];
                if (Muscles.TryGetValue(name, out var value) ||
                    Muscles.TryGetValue(name.Replace("Left ", "").Replace("Right ", ""), out value))
                {
                    result[i] = value;
                }
            }

            return result;
        }

        /// <summary>関節を1つずつ、可動域の両端まで動かす姿勢</summary>
        public static readonly IReadOnlyList<CheckPose> Joints = new (string muscle, string minus, string plus)[]
        {
            ("Spine Front-Back", "腰を前に曲げる", "腰を反らす"),
            ("Spine Left-Right", "腰を左に曲げる", "腰を右に曲げる"),
            ("Spine Twist Left-Right", "腰を左にひねる", "腰を右にひねる"),
            ("Chest Front-Back", "胸を前に曲げる", "胸を反らす"),
            ("Chest Left-Right", "胸を左に曲げる", "胸を右に曲げる"),
            ("Chest Twist Left-Right", "胸を左にひねる", "胸を右にひねる"),
            ("UpperChest Front-Back", "胸の上を前に曲げる", "胸の上を反らす"),
            ("UpperChest Left-Right", "胸の上を左に曲げる", "胸の上を右に曲げる"),
            ("UpperChest Twist Left-Right", "胸の上を左にひねる", "胸の上を右にひねる"),
            ("Neck Nod Down-Up", "首を下に向ける", "首を上に向ける"),
            ("Neck Tilt Left-Right", "首を左に傾ける", "首を右に傾ける"),
            ("Neck Turn Left-Right", "首を左に回す", "首を右に回す"),
            ("Upper Leg Front-Back", "脚を前に上げる", "脚を後ろに引く"),
            ("Upper Leg In-Out", "脚を閉じる", "脚を開く"),
            ("Upper Leg Twist In-Out", "脚を内にひねる", "脚を外にひねる"),
            ("Lower Leg Stretch", "膝を曲げる", "膝を伸ばす"),
            ("Lower Leg Twist In-Out", "すねを内にひねる", "すねを外にひねる"),
            ("Foot Up-Down", "足首を上に曲げる", "足首を下に伸ばす"),
            ("Foot Twist In-Out", "足首を内にひねる", "足首を外にひねる"),
            ("Toes Up-Down", "つま先を上げる", "つま先を下げる"),
            ("Shoulder Down-Up", "肩を下げる", "肩を上げる"),
            ("Shoulder Front-Back", "肩を前に出す", "肩を後ろに引く"),
            ("Arm Down-Up", "腕を下ろす", "腕を上げる"),
            ("Arm Front-Back", "腕を前に出す", "腕を後ろに引く"),
            ("Arm Twist In-Out", "腕を内にひねる", "腕を外にひねる"),
            ("Forearm Stretch", "肘を曲げる", "肘を伸ばす"),
            ("Forearm Twist In-Out", "前腕を内にひねる", "前腕を外にひねる"),
            ("Hand Down-Up", "手首を下に曲げる", "手首を上に曲げる"),
            ("Hand In-Out", "手首を内に曲げる", "手首を外に曲げる"),
        }.SelectMany(j => new[] { new CheckPose(j.minus, (j.muscle, -1)), new CheckPose(j.plus, (j.muscle, 1)) }).ToArray();

        /// <summary>いくつもの関節が同時に動く、よくある姿勢</summary>
        public static readonly IReadOnlyList<CheckPose> Common = new[]
        {
            new CheckPose("気を付け", ("Arm Down-Up", -1)),
            new CheckPose("万歳", ("Arm Down-Up", 1), ("Shoulder Down-Up", 1)),
            new CheckPose("胸の前で腕を組む", ("Arm Down-Up", -0.5f), ("Arm Front-Back", -0.6f), ("Forearm Stretch", -0.7f)),
            new CheckPose("前にかがむ", ("Spine Front-Back", -1), ("Chest Front-Back", -1), ("UpperChest Front-Back", -1), ("Upper Leg Front-Back", -0.5f), ("Arm Down-Up", -0.6f)),
            new CheckPose("後ろに反る", ("Spine Front-Back", 1), ("Chest Front-Back", 1), ("UpperChest Front-Back", 1), ("Upper Leg Front-Back", 1)),
            new CheckPose("上半身を左にひねる", ("Spine Twist Left-Right", -1), ("Chest Twist Left-Right", -1), ("UpperChest Twist Left-Right", -1)),
            new CheckPose("上半身を右にひねる", ("Spine Twist Left-Right", 1), ("Chest Twist Left-Right", 1), ("UpperChest Twist Left-Right", 1)),
            new CheckPose("大股で歩く", ("Left Upper Leg Front-Back", -0.3f), ("Right Upper Leg Front-Back", 1), ("Right Lower Leg Stretch", 0.4f), ("Arm Down-Up", -0.7f), ("Left Arm Front-Back", 0.7f), ("Right Arm Front-Back", -0.3f)),
            new CheckPose("椅子に座る", ("Upper Leg Front-Back", -0.7f), ("Lower Leg Stretch", -0.1f), ("Arm Down-Up", -0.8f), ("Forearm Stretch", 0.1f)),
            new CheckPose("しゃがむ", ("Upper Leg Front-Back", -1), ("Lower Leg Stretch", -1), ("Foot Up-Down", -1), ("Spine Front-Back", -0.6f), ("Arm Front-Back", -0.4f)),
            new CheckPose("正座する", ("Upper Leg Front-Back", -0.7f), ("Lower Leg Stretch", -1), ("Foot Up-Down", 1), ("Arm Down-Up", -0.8f)),
        };

        public static IReadOnlyList<CheckPose> All { get; } = Common.Concat(Joints).ToArray();
    }
}
