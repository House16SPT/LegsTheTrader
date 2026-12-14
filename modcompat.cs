using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Tables;
using System.Reflection;

namespace Legs;

[Injectable(TypePriority = OnLoadOrder.PostLoad + 50000)]
public class LegsModCompat(
    ISptLogger<LegsModCompat> logger,
    TemplateTable templateTable,
    SPTarkov.Server.Core.Helpers.Server.ModHelper modHelper
) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var pathToMod = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        var catagories = modHelper.GetJsonDataFromFile<Dictionary<string,string>>(pathToMod,"data/catagories.jsonc");
        var catagorieIDs = catagories.Values.ToHashSet();
        var modQuest = modHelper.GetJsonDataFromFile<Dictionary<string, List<string>>>(pathToMod,"data/mQuests.jsonc");


        //create a dictionary of weaponIDs with their value being their parent ID
        Dictionary<string,string> weapons = templateTable.Items.Values
            .Where(x => catagorieIDs.Contains(x.Parent.ToString()))
            .ToDictionary(x=>x.Id.ToString(),x=>x.Parent.ToString()); // ID : Parent

        var added = 0;
        
        foreach (var (weapon,parentId) in weapons)
        {
            //check the weapons parent id against our legs quest list.
            if(!modQuest.TryGetValue(parentId, out var quests)) continue;
            foreach(var quest in quests)
            {
                //if quest is within the correct parent group send to addweapon function.
                added += addweapon(quest,weapon);
            }
        }

        logger.Success($"[LEGS] Found {weapons.Count} weapons, made {added} quest additions");
        logger.Success("[LEGS] Post Load Complete");
        return Task.CompletedTask;
    }

    private int addweapon(string q,string weapon)
    {
        //checks if there is a typo in the questid before heading into database
        if (!templateTable.Quests.TryGetValue(q, out var quest))
        {
            logger.Warning($"[LEGS] Quest {q} not found");
            return 0;
        }

        if (quest.Conditions == null) return 0;
        if (quest.Conditions.AvailableForFinish == null) return 0;

        var added = 0;
        //traverse the quest and add the weapon id
        foreach (var condition in quest.Conditions.AvailableForFinish)
        {
            if (condition.Counter == null) continue;
            if (condition.Counter.Conditions == null) continue;
            foreach (var counter in condition.Counter.Conditions)
            {
                if(counter.Weapon == null || counter.Weapon.Count == 0) continue;
                if (counter.Weapon.Add(weapon)) added++;
            }
        }
        return added; //returns how many additions were made. 
        //for us this should be 1 each function call as legs quests dont have multiple finish conditions
    }
}