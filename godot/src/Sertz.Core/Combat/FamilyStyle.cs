namespace Sertz.Core.Combat;

// Promotions inherit the family's four inputs. Changing family never clears a slot's cooldown.
public sealed class FamilyStyle
{
    public string Family { get; }
    public string Hint { get; }
    public string Route { get; }
    public bool FinisherMark => Family == "warrior";
    public bool FrostSlash => Family == "mage";
    public bool DashShock => Family == "thief";
    public int FinisherAura => Family == "pirate" ? 24 : 0;
    private readonly Dictionary<HaruSkillId, HaruSkillSpec> _skills;

    private FamilyStyle(string family, string hint, string route, params HaruSkillSpec[] skills)
    {
        Family = family;
        Hint = hint;
        Route = route;
        _skills = skills.ToDictionary(s => s.Id);
    }

    public HaruSkillSpec Skill(HaruSkillId id) => _skills[id];
    public float Reach(HaruSkillId id) => Skill(id).Reach;

    private static readonly HaruSkillSpec Q = HaruSwordsmanship.Skills[HaruSkillId.CrimsonSlash];
    private static readonly HaruSkillSpec E = HaruSwordsmanship.Skills[HaruSkillId.StarlightBrand];
    private static readonly HaruSkillSpec R = HaruSwordsmanship.Skills[HaruSkillId.ResonanceDetonate];
    private static readonly HaruSkillSpec F = HaruSwordsmanship.Skills[HaruSkillId.Issen];

    private static readonly FamilyStyle Warrior = new("warrior",
        "연격 막타로 낙인을 새겨요. 검기 40에서 반격 중 초신성을 터뜨리면 22를 돌려받아 일섬까지 이어져요.",
        "열상 → 낙인 → 기폭 → 일섬", Q, E, R, F);
    private static readonly FamilyStyle Ranger = new("ranger",
        "표식이 있는 적을 관통하면 검기를 20 더 얻어요. 적이 다가오면 후퇴로 거리를 벌리세요.",
        "표식 → 관통 → 화살비",
        Q with { Name = "관통 사격", Label = "관통", RoleTag = "표식 연계", Reach = 215, Aim = SkillAim.Pierce, SwordAuraGain = 8 },
        E with { Name = "사냥꾼의 표식", Label = "표식", RoleTag = "단일 낙인", Reach = 215, Aim = SkillAim.Single, SwordAuraCost = 0, SwordAuraGain = 12 },
        R with { Name = "질풍 후퇴", Label = "후퇴", RoleTag = "기폭·이탈", Reach = 215, Step = -84 },
        F with { Name = "화살비", Label = "화살비", RoleTag = "원거리 폭발", Reach = 270, Aim = SkillAim.Burst, Step = 0 });
    private static readonly FamilyStyle Mage = new("mage",
        "냉기에 뇌격을 맞히면 과부하로 빙탄이 다시 준비돼요. 빙탄과 뇌격 사이에 술식을 넣으면 초신성이 터져요.",
        "빙탄 → 뇌격 → 빙탄",
        Q with { Name = "빙탄", Label = "빙탄", RoleTag = "출혈·냉기", Reach = 195, Aim = SkillAim.Burst, SwordAuraGain = 25 },
        E with { Name = "삼중 술식", Label = "술식", RoleTag = "범위 낙인", Reach = 195, Aim = SkillAim.Burst },
        R with { Name = "뇌격", Label = "뇌격", RoleTag = "냉기 연계", Reach = 195, Aim = SkillAim.Burst },
        F with { Name = "원소 폭발", Label = "폭발", RoleTag = "출혈·낙인", Aim = SkillAim.Burst, Step = 0 });
    private static readonly FamilyStyle Thief = new("thief",
        "회피로 스친 적은 감전돼요. 감전된 적을 암습하면 낙인을 새기고 검기를 22 더 얻어요.",
        "회피 → 암습 → 참수",
        Q with { Name = "그림자 암습", Label = "암습", RoleTag = "감전 연계" },
        E with { Name = "독아 낙인", Label = "독아" },
        R with { Name = "연쇄 기폭", Label = "연폭", RoleTag = "감전 폭발" },
        F with { Name = "그림자 참수", Label = "참수" });
    private static readonly FamilyStyle Pirate = new("pirate",
        "연격 막타로 검기를 24 더 얻어요. 만조로 혈액 폭발을 일으키면 검기를 25 돌려받아요.",
        "연격 3타 → 포격 → 만조 → 연막",
        Q with { Name = "권총 사격", Label = "사격", Aim = SkillAim.Single, Reach = 205 },
        E with { Name = "포격", Label = "포격", RoleTag = "범위 낙인", Aim = SkillAim.Burst, Reach = 190 },
        R with { Name = "연막", Label = "연막", RoleTag = "쇠약·기폭" },
        F with { Name = "만조", Label = "만조", RoleTag = "낙인 연계", InflictedStacks = 2, Step = 0 });

    public static FamilyStyle For(string family) => family switch
    {
        "ranger" => Ranger, "mage" => Mage, "thief" => Thief, "pirate" => Pirate, _ => Warrior
    };
}
