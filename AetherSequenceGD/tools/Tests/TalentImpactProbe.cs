using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Progression;
using System.Reflection;
using System.Text.Json;

namespace AetherSequence.Tests;

internal static class TalentImpactProbe
{
    public static int Run(string[] args)
    {
        string path=args.FirstOrDefault(x=>x.StartsWith("--output="))?[9..]??"talent-impact.json";
        var rows=new List<object>();var ineffective=new List<string>();
        foreach(var cls in new[]{PlayerClass.Mage,PlayerClass.Archer,PlayerClass.Samurai})
        foreach(var card in Cards.All.Where(c=>c.Fits(cls)))
        {
            var p=new PlayerLogic{Class=cls,Buffer=new SpellBuffer()};p.ApplyClass();p.Hp=Math.Max(1,p.MaxHp-40);
            if(!card.Available(p))continue;
            var before=Snapshot(p);card.Apply(p);var after=Snapshot(p);
            var changes=after.Where(x=>!before.TryGetValue(x.Key,out var old)||old!=x.Value)
                .ToDictionary(x=>x.Key,x=>new{before=before.GetValueOrDefault(x.Key),after=x.Value});
            if(changes.Count==0)ineffective.Add(cls+":"+card.Name);
            rows.Add(new{cls=cls.ToString(),card=card.Name,description=card.Desc,changes});
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path,JsonSerializer.Serialize(new{cards=Cards.All.Count,applications=rows.Count,ineffective,rows},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine($"[talent-impact] cards={Cards.All.Count} applications={rows.Count} unchanged={ineffective.Count}");
        return ineffective.Count==0?0:1;
    }

    private static Dictionary<string,string> Snapshot(PlayerLogic p)
    {
        var values=new Dictionary<string,string>();
        void Read(object? obj,string prefix)
        {
            if(obj is null)return;
            foreach(var field in obj.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public))
            {
                object? value=field.GetValue(obj);
                if(value is Array array)values[prefix+field.Name]=string.Join(",",array.Cast<object>().Select(x=>x.ToString()));
                else if(value is not null&&(value.GetType().IsPrimitive||value is decimal||value is Enum))
                    values[prefix+field.Name]=Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture)??"";
            }
            foreach(var property in obj.GetType().GetProperties(BindingFlags.Instance|BindingFlags.Public))
            {
                if(property.GetIndexParameters().Length!=0||!property.CanRead)continue;
                if(!property.PropertyType.IsPrimitive&&!property.PropertyType.IsEnum)continue;
                values[prefix+property.Name]=Convert.ToString(property.GetValue(obj),System.Globalization.CultureInfo.InvariantCulture)??"";
            }
        }
        Read(p,"");Read(p.Buffer,"Buffer.");Read(p.Samurai,"Samurai.");
        values["DamageMultiplier"]=p.DamageMultiplier.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return values;
    }
}
