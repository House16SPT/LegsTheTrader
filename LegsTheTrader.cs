using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Utils;
using System.Diagnostics;
using System.Reflection;
using WTTServerCommonLib.Services;
using WTTServerCommonLib.Services.ItemServiceHelpers;
using Path = System.IO.Path;



namespace Legs;

// This record holds the various properties for your mod
public record ModMetadata : IModMetadata
{
    public  string ModGuid { get; init; } = "com.house16.legs";
    public  string Name { get; init; } = "Legs";
    public  string Author { get; init; } = "House16";
    public  List<string>? Contributors { get; init; } = ["Clodan", "CWX"];
    public  SemanticVersioning.Version Version { get; init; } = new("3.0.0");
    public  SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.0");
    public  List<string>? Incompatibilities { get; init; } = ["ReadJsonConfigExample"];
    public  Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; } = new()
    {
        ["com.wtt.commonlib"] = new SemanticVersioning.Range("~3.0.0")
    };
    public  string? Url { get; init; } = "https://github.com/House16SPT/LegsTheTrader";
    public  string License { get; init; } = "MIT";
    public bool HasPrepatcher {get;init;} = false;
}

/// <summary>
/// Feel free to use this as a base for your mod
/// </summary>
[Injectable(TypePriority = OnLoadOrder.TraderRegistration + 2)]
public class AddTraderWithAssortJson(
    ISptLogger<AddTraderWithAssortJson> logger,
    SPTarkov.Server.Core.Helpers.Server.ModHelper modHelper,
    ImageRouter imageRouter,
    TraderConfig traderConfig,
    TemplateTable templateTable,
    RagfairConfig ragfairConfig,
    TimeUtil timeUtil,
    AddCustomTraderHelper addCustomTraderHelper, // This is a custom class we add for this mod, we made it injectable so it can be accessed like other classes here
    WTTServerCommonLib.WTTServerCommonLib wttCommon
)
    : IOnLoad
{
    private const string GunConnoisseurId = "66a75b44243a6548ff5e5ff9";

    private static readonly Dictionary<string, string> GunCalibers = new()
    {
        ["69adc1296e219c567098c450"] = "7.62x54 R",
        ["694335c757b4898c5ea65ce0"] = "9x39",
        ["69c36c0a382b750bcdc01658"] = "9x19",
    };

    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        // A path to the mods files we use below
        var pathToMod = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());

        // A relative path to the trader icon to show
        var traderImagePath = Path.Combine(pathToMod, "data/Legs.jpg");

        // The base json containing trader settings we will add to the server
        var traderBase = modHelper.GetJsonDataFromFile<TraderBase>(pathToMod, "data/base.json");
        


        // Create a helper class and use it to register our traders image/icon + set its stock refresh time
        imageRouter.AddRoute(traderBase.Avatar.Replace(".jpg", ""), traderImagePath);
        addCustomTraderHelper.SetTraderUpdateTime(traderConfig, traderBase, timeUtil.GetHoursAsSeconds(1), timeUtil.GetHoursAsSeconds(2));

        // Add our trader to the config file, this lets it be seen by the flea market
        ragfairConfig.Traders.TryAdd(traderBase.Id, true);

        //add empty assort
        addCustomTraderHelper.AddTraderWithEmptyAssortToDb(traderBase);

        // Add localisation text for our trader to the database so it shows to people playing in different languages
        addCustomTraderHelper.AddTraderToLocales(traderBase, "Legs", "Welcome to Leg's");

        // Get the assort data from JSON
        var assort = modHelper.GetJsonDataFromFile<TraderAssort>(pathToMod, "data/assort.json");

        //Quest import using WTT COMMON LIB AND Item Import
        var assembly = Assembly.GetExecutingAssembly();

        await wttCommon.CustomQuestService.CreateCustomQuests(assembly);
        await wttCommon.CustomItemServiceExtended.CreateCustomItems(assembly);
        await wttCommon.CustomLootspawnService.CreateCustomLootSpawns(assembly);

        // Save the data we loaded above into the trader we've made
        addCustomTraderHelper.OverwriteTraderAssort(traderBase.Id, assort);

        var weapQuest = modHelper.GetJsonDataFromFile<Dictionary<string, List<string>>>(pathToMod,"data/quests.jsonc");

        addWeaponToQuests(weapQuest);

        logger.Success("[LEGS] Legs Loaded: Happy Building!");

    }

    void addWeaponToQuests(Dictionary<string, List<string>>weapQuest)
    {
        bool debug = true;
        var quests = templateTable.Quests;
        foreach (var (weapon,qIDs) in weapQuest){
            //logger.Critical(weapon);
            foreach (var wQuest in qIDs)
            {
                //logger.Critical("Key found");
                if (!quests.TryGetValue(wQuest,out var quest))
                {
                    continue;
                }

                if (quest.Conditions == null) continue;
                if (quest.Conditions.AvailableForFinish == null) continue;

                
                foreach (var condition in quest.Conditions.AvailableForFinish)
                {
                    //logger.Critical("condition");
                    if (condition == null) continue;

                    if (condition.ConditionType is "HandoverItem" or "FindItem" or "SellItemToTrader")
                    {
                        if (condition.Target?.List is not { Count: > 0 } targets) continue;
                        if (!targets.Contains(weapon))
                        {
                            condition.Target.List.Add(weapon);
                            if (debug) logger.Info($"[LEGS] Added {weapon} to {quest.QuestName} (target {condition.Id})");
                        }
                    }

                    if (condition.Counter == null) continue;
                    if (condition.Counter.Conditions == null) continue;

                    foreach (var counter in condition.Counter.Conditions)
                    {
                        if (counter == null) continue;
                        if (counter.Weapon == null || counter.Weapon.Count == 0) continue;

                        if (quest.Id == GunConnoisseurId)
                        {
                            //check our weapon caliber from dictionary, output caliber
                            if (!GunCalibers.TryGetValue(weapon, out var caliber)) continue;
                            //check for the counters weapon caliber and if not applicable to current caliber continue
                            if (counter.WeaponCaliber == null || !counter.WeaponCaliber.Contains(caliber))continue;
                        }

                        //add weapon to counter and if debug enable print dialogue
                        if(counter.Weapon.Add(weapon) && debug){
                            if(debug) logger.Info($"[LEGS] Added {weapon} to quest: {quest.QuestName} (target {counter.Id})");
                        }
                    }
                }
            }
        }
    }
}