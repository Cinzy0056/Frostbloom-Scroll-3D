using System.Collections.Generic;
using UnityEngine;

public static class CharacterTraitPool
{
    public readonly struct Trait
    {
        public string Category { get; }
        public string Text { get; }

        internal Trait(string category, string text)
        {
            Category = category;
            Text = text;
        }
    }

    private static readonly string[] Categories =
    {
        "先天体质", "灵根资质", "天资悟性", "气运命格", "出身门第", "缺陷诅咒"
    };

    private static readonly string[][] Tables =
    {
        new[] { "普通凡胎", "雪胎", "冰肌玉骨", "寒髓之体", "玄冰道体", "霜灵体", "素雪体", "玉髓灵体",
            "无垢灵胎", "先天空灵体", "琉璃道体", "太阴道体", "纯阴之体", "纯阳之体", "混沌胎", "天生道胎",
            "悟道体", "冰脉", "寒髓", "素骨" },
        new[] { "单灵根", "双灵根", "三灵根", "五行杂灵根", "伪灵根", "隐灵根", "变异灵根", "冰灵根",
            "霜灵根", "雪灵根", "水木双灵", "金水相生", "雷灵根", "风灵根", "上品灵根", "天灵根", "地灵根" },
        new[] { "天资卓绝", "天资平平", "绝顶慧根", "悟性通天", "一点即透", "过目不忘", "举一反三", "灵台清明",
            "心窍玲珑", "道心通明", "道心无垢", "天生道心", "生而知霜" },
        new[] { "大气运", "气运平平", "命格清贵", "命格孤煞", "天煞孤星", "命里逢贵", "命里带劫", "功德加身",
            "逆命之格", "无命格", "命硬如铁", "福缘深厚", "逢凶化吉" },
        new[] { "宗门嫡传", "宗门旁支", "长老亲传", "遗孤", "山民之子", "采冰人之子", "世家庶出", "世家嫡子",
            "罪族之后", "守墓人之后", "天生无名", "霜照阙记名", "千雪阶上生", "凝笺殿中醒", "月霜台上悟", "静雪廊下长" },
        new[] { "无", "灵脉残缺", "心脉旧伤", "寒气入骨", "体弱畏风", "每逢寒夜发作", "血脉反噬", "寿元不足",
            "短命之相", "天罚在身", "记忆缺失", "情感封闭", "每逢突破必逢厄", "天道不容" }
    };

    public static IReadOnlyList<Trait> RollAllTraits()
    {
        var result = new Trait[Tables.Length];
        for (int i = 0; i < Tables.Length; i++)
            result[i] = new Trait(Categories[i], Tables[i][Random.Range(0, Tables[i].Length)]);
        return System.Array.AsReadOnly(result);
    }

    internal static string FontSample
    {
        get
        {
            var text = new System.Text.StringBuilder(string.Concat(Categories));
            foreach (var table in Tables)
                foreach (string title in table)
                    text.Append(title);
            return text.ToString();
        }
    }
}
