using Godot;
using C = ClientPackets;
using S = ServerPackets;
namespace Crystal.Native;

public partial class NativeSmoke
{
    private async Task VerifyItemFailures()
    {
        if (!(Environment.GetEnvironmentVariable("MIR2_CLIENT_CACHE") ?? "").Contains("/mir2-companions-pets-", StringComparison.Ordinal) || AssetsPortIsDefault()) throw new Exception("仅允许隔离物品失败/宠物成长验证。");
        stage = "item failure login";
        await Until(() => Client.HandshakeReady); Client.Login("PetKeeper", "Native123");
        Client.Send(new C.StartGame { CharacterIndex = (await Packet<S.LoginSuccess>()).Characters.Single().Index });
        await Until(() => State.User != null && !Client.World.Loading);
        var user = State.User!; var gold = user.Gold;
        var ring = user.Inventory.Single(item => item?.Info.Name == "隔离等级失败戒指");
        var count = ring.Count; packets.RemoveAll(packet => packet is S.ItemActionFailure or S.EquipItem);
        Client.UseItem(ring.UniqueID);
        await Until(() => packets.OfType<S.EquipItem>().Any(packet => packet.UniqueID == ring.UniqueID && !packet.Success));
        var reason = packets.OfType<S.ItemActionFailure>().Single(packet => packet.UniqueID == ring.UniqueID).Reason;
        if (!reason.Contains("60级") || !reason.Contains("40级") || user.Inventory.Single(item => item?.UniqueID == ring.UniqueID).Count != count || user.Gold != gold)
            throw new Exception("真实等级失败没有准确原因或改变资产。");
        var contract = user.Inventory.Single(item => item?.Info.Type == ItemType.Pets && PetCompanions.IsPet((IntelligentCreatureType)item.Info.Shape));
        var owned = user.IntelligentCreatures.Single(pet => PetCompanions.Family(pet.PetType) == PetCompanions.Family((IntelligentCreatureType)contract.Info.Shape));
        var pets = user.IntelligentCreatures.Count; var contractCount = contract.Count;
        if (State.Me?.RidingMount != true) { Client.Send(new C.Chat { Message = "@骑乘" }); await Until(() => State.Me?.RidingMount == true); }
        stage = "owned pet contract while mounted"; Client.UseItem(contract.UniqueID);
        await Until(() => user.CreatureSummoned && user.SummonedCreatureType == owned.PetType);
        if (user.Inventory.Single(item => item?.UniqueID == contract.UniqueID).Count != contractCount || user.IntelligentCreatures.Count != pets ||
            !State.Me!.RidingMount || user.Gold != gold) throw new Exception("同类灵契切换消耗物品、降级、重复领养或意外下马。");
        await Until(() => State.Actors.Values.Any(actor => actor.AI == 64 && actor.MasterObjectId == user.ObjectID && !actor.Dead));
        var petActor = State.Actors.Values.Single(actor => actor.AI == 64 && actor.MasterObjectId == user.ObjectID && !actor.Dead);
        if (petActor.Name != user.Name + "的宠物" || CompanionPetPresentation.Scale(petActor) != .75f) throw new Exception("真实宠物名称或模型尺寸不正确。");
        await Until(() => Client.World.ActorBody(petActor, Environment.TickCount64) != null);
        WindowCall("ShowEquipmentPage", 0); await Screenshot("item-failure-pet-growth");
        WindowField<Control>("equipment").Hide(); Client.World.ShowMonsterNames = true;
        await Screenshot("pet-growth-world");
        GD.Print("PASS native Godot/TCP: exact 60/40-level refusal, unchanged assets, mounted owned-pet contract switches without consumption, 75% pet scale and owner-only name.");
        await Client.Quit();
    }
}
