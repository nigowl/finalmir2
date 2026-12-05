using System.Drawing;
﻿using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects
{
    public class IntelligentCreatureObject : MonsterObject
    {
        public bool Summoned;
        public string CustomName { get { return CreatureInfo.CustomName; } set { CreatureInfo.CustomName = value; } }

        public UserIntelligentCreature CreatureInfo;

        public IntelligentCreatureType PetType = IntelligentCreatureType.None;

        public ItemGrade GradeFilter = ItemGrade.None;

        public IntelligentCreatureRules CreatureRules = new IntelligentCreatureRules();
        public IntelligentCreatureItemFilter ItemFilter { get { return CreatureInfo.Filter; } set { CreatureInfo.Filter = value; } }

        public IntelligentCreaturePickupMode CurrentPickupMode { get { return CreatureInfo.petMode; } set { CreatureInfo.petMode = value; } }

        public List<MapObject> TargetList = new List<MapObject>();
        public bool FillingTargetList = false;
        public bool DoTargetList = false;
        public bool TargetListTargetClean = false;

        public int Fullness { get { return CreatureInfo.Fullness; } set { CreatureInfo.Fullness = value; } }
        public long FullnessTicker = 0;
        public const long FullnessDelay = Settings.Second;

        public bool DoDelayedPickup = false;
        public long DelayedpickupTicker = 0;
        public const long DelayedpickupDelay = Settings.Second;//1 second

        public long CreatureTime;

        public long BlackstoneTime { get { return CreatureInfo.BlackstoneTime; } set { CreatureInfo.BlackstoneTime = value; } }
        public const long BlackstoneProduceTime = 10800;//3 hours in seconds

        public long PearlTicker = 0;
        public const long PearlProduceCount = 1000;//1000 items = 1 pearl

        public long AnimvariantTicker = 0;
        public const long AnimvariantDelay = 10 * Settings.Second;//10 seconds

        public long MaintainfoodTime { get { return CreatureInfo.MaintainFoodTime; } set { CreatureInfo.MaintainFoodTime = value; } }

        public long TimedSayTicker = 0;
        public const long TimedSayDelay = 20 * Settings.Second;

        private bool shortcheck = true;
        private readonly Server.Helpers.FollowerPath companionPath = new();
        private readonly Dictionary<uint, long> unreachablePickups = new();

        public override bool Blocking
        {
            get
            {
                return false;
            }
        }

        protected override bool CanMove
        {
            get
            {
                return Envir.Time > MoveTime && Envir.Time > ActionTime;
            }
        }

        public override string Name
        {
            get { return Master != null && PetCompanions.IsPet(PetType) ? Master.Name + "的宠物" :
                Master == null ? CustomName : (Dead ? CustomName : GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CustomNameMastersPet), CustomName, Master.Name)); }
            set { throw new NotSupportedException(); }
        }
        protected override bool CanAttack
        {
            get
            {
                return !Dead && Envir.Time > AttackTime && Envir.Time > ActionTime;
            }
        }

        public override ObjectType Race
        {
            get { return ObjectType.Creature; }
        }

        public override bool IgnoresNoPetRestriction => true;


        public IntelligentCreatureObject(MonsterInfo info) : base(info)
        {
            ActionTime = Envir.Time + 1000;
            PetType = (IntelligentCreatureType)info.Effect;
        }

        public override void RefreshAll()
        {
            base.RefreshAll();
            // 原怪物400ms下限会抹平高级宠物成长，装饰宠物使用自己的逐级速度。
            if (PetCompanions.IsPet(PetType)) MoveSpeed = PetCompanions.MoveMilliseconds(PetType);
        }

        public override bool Walk(MirDirection direction)
        {
            if (!base.Walk(direction)) return false;
            if (PetCompanions.IsPet(PetType)) ActionTime = Math.Min(ActionTime, Envir.Time + MoveSpeed);
            return true;
        }

        public override void SetOperateTime()
        {
            base.SetOperateTime();

            var time = OperateTime;

            if (CreatureTime < time && CreatureTime > Envir.Time)
                time = RoamTime;

            if (OperateTime <= Envir.Time || time < OperateTime)
                OperateTime = time;
        }

        public override void Process()
        {
            RefreshNameColour();

            if (Target != null && (Target.CurrentMap != CurrentMap || !Functions.InRange(CurrentLocation, Target.CurrentLocation, Globals.DataRange)))
                Target = null;

            if (Dead && Envir.Time >= DeadTime)
            {
                CurrentMap.RemoveObject(this);
                if (Master != null)
                {
                    Master.Pets.Remove(this);
                    Master = null;
                }

                Despawn();
                return;
            }

            if (Envir.Time > CreatureTime)
            {
                CreatureTime = Envir.Time + Settings.Second;

                ProcessBlackStoneProduction();
                ProcessMaintainFoodBuff();
            }

            if (Fullness == 0 && !PetCompanions.IsPet(PetType))//unable to operate with food level 0
            {
                CreatureTimedSay(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.IAmStarving));
                return;
            }

            DecreaseFullness(1);//Decrease Feeding

            if (DoDelayedPickup && Target != null && DoTargetList)//delayed pickup
            {
                if (Envir.Time > DelayedpickupTicker)
                {
                    PickupAllItems(Target.CurrentLocation);
                    Target = null;
                    DoDelayedPickup = false;

                    if (TargetList.Count > 0)
                    {
                        TargetList.RemoveAt(0);
                    }

                    if (TargetList.Count == 0)
                    {
                        DoTargetList = false;
                        TargetListTargetClean = false;
                        return;
                    }
                }
                else return;
            }

            if (DoTargetList)//Semi-auto | mouse pickup
            {
                ProcessTargetList();
                return;
            }

            if (Target == null)
            {
                shortcheck = true;
                FindTarget();
            }

            if (Target == null) ProcessAI();
            else ProcessTarget();

            ProcessRegen();
        }

        public void ProcessAnimVariant()
        {
            if (PetCompanions.IsPet(PetType)) return;
            
            if (Envir.Time > AnimvariantTicker)
            {
                AnimvariantTicker = Envir.Time + AnimvariantDelay;
                ActionTime = Envir.Time + 300;
                AttackTime = Envir.Time + AttackSpeed;

                switch (PetType)
                {
                    case IntelligentCreatureType.BabyDragon:
                    case IntelligentCreatureType.OlympicFlame:
                        if (Envir.Random.Next(10) > 5)
                            Broadcast(new S.ObjectAttack { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation, Type = 1 });
                        else
                            Broadcast(new S.ObjectAttack { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation, Type = 2 });
                        break;
                    case IntelligentCreatureType.BabySnowMan:
                        Broadcast(new S.ObjectAttack { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation, Type = 1 });
                        break;
                    default:
                        switch(Envir.Random.Next(10))
                        {
                            case 0:
                                Broadcast(new S.ObjectAttack { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation });
                                break;
                            case 1:
                            case 2:
                            case 3:
                                Broadcast(new S.ObjectAttack { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation, Type = 1 });
                                break;
                            case 4:
                            case 5:
                            case 6:
                                Broadcast(new S.ObjectAttack { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation, Type = 2 });
                                break;
                            case 7:
                            case 8:
                            case 9:
                                Broadcast(new S.ObjectAttack { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation, Type = 3 });
                                break;
                        }
                        break;
                }
            }
        }

        public void ProcessBuffs()
        {
            //bool refresh = false;
            //if (refresh) RefreshAll();
        }

        protected override void ProcessAI()
        {
            if (Dead) return;

            if (Master != null)
            {
                if ((Master.PMode == PetMode.Both || Master.PMode == PetMode.MoveOnly))
                {
                    if (!Functions.InRange(CurrentLocation, Master.CurrentLocation, Globals.DataRange) || CurrentMap != Master.CurrentMap)
                    {
                        Target = null;
                        PetRecall();
                    }
                }
            }

            if (Target == null)
            {
                shortcheck = true;
                FindTarget();
            }
            if (Target == null)
            {
                ProcessSearch();
                ProcessRoam();
            }
            ProcessTarget();
        }      
        
        protected override void ProcessSearch()
        {
            if (Target == null)
            {
                shortcheck = true;
                FindTarget();
            }
            if (Target != null) return;
            if (Envir.Time < SearchTime) return;

            SearchTime = Envir.Time + SearchDelay;

            if (Target == null || Envir.Random.Next(3) == 0) FindTarget();
        }
        protected override void ProcessRoam()
        {
            if (Target == null) FindTarget();
            if (Target != null || Envir.Time < RoamTime) return;

            //if (ProcessRoute()) return;
            RoamTime = Envir.Time + (PetCompanions.IsPet(PetType) ? MoveSpeed : 500);

            if (Master != null)
            {
                if (!Functions.InRange(CurrentLocation, Master.CurrentLocation, 2))
                {
                    if (PetCompanions.IsPet(PetType)) CheckAndMoveTo(Master.CurrentLocation);
                    else MoveTo(Functions.PointMove(Master.CurrentLocation,Master.Direction, -2));
                }
                else
                    if (Envir.Random.Next(100) >= 60) ProcessAnimVariant();//random anims
            }
        }
        
        protected override void ProcessTarget()
        {
            if (Target == null || !CanAttack) return;
            if (PetCompanions.IsPet(PetType) && !ReachablePickup(Target)) { Target = null; FindTarget(); return; }

            if (Target.CurrentLocation == CurrentLocation || (!CheckAndMoveTo(Target.CurrentLocation) && Functions.InRange(CurrentLocation, Target.CurrentLocation, 1)))
            {
                Attack();

                if (Target == null)
                {
                    shortcheck = true;
                    FindTarget();
                }
                return;
            }
        }
        
        protected override void FindTarget()
        {
            if (Dead) return;

            if (!PetCompanions.IsPet(PetType) && Fullness < CreatureRules.MinimalFullness) return;

            //do automatic pickup/find
            if (PetCompanions.IsPet(PetType) || CreatureRules.AutoPickupEnabled && CurrentPickupMode == IntelligentCreaturePickupMode.Automatic)
            {
                FindItemTarget();
            }
        }

        private void FindItemTarget()
        {
            if (Master == null) return;

            int range = PetCompanions.IsPet(PetType) ? PetCompanions.PickupRange(PetType) : shortcheck ? 4 : CreatureRules.AutoPickupRange;

            for (int d = 0; d <= range; d++)
            {
                for (int y = CurrentLocation.Y - d; y <= CurrentLocation.Y + d; y++)
                {
                    if (y < 0) continue;
                    if (y >= CurrentMap.Height) break;

                    for (int x = CurrentLocation.X - d; x <= CurrentLocation.X + d; x += Math.Abs(y - CurrentLocation.Y) == d ? 1 : d * 2)
                    {
                        if (x < 0) continue;
                        if (x >= CurrentMap.Width) break;

                        Cell cell = CurrentMap.GetCell(x, y);
                        if (!cell.Valid || cell.Objects == null) continue;

                        for (int i = 0; i < cell.Objects.Count; i++)
                        {
                            MapObject ob = cell.Objects[i];
                            if (ob == null) continue;
                            if (ob.Race != ObjectType.Item) continue;
                            if (ob.Owner != null && ob.Owner != this && ob.Owner != Master && !IsMasterGroupMember(ob.Owner)) continue;

                            ItemObject item = (ItemObject)ob;
                            if (item.ManuallyDroppedBy(Master as PlayerObject)) continue;
                            if (PetCompanions.IsPet(PetType) && (!Functions.InRange(item.CurrentLocation, Master.CurrentLocation, Globals.DataRange) || !ReachablePickup(item))) continue;
                            if (item.Item != null)
                            {
                                if (!((PlayerObject)Master).CanGainItem(item.Item)) continue;
                                if (CheckItemAgainstFilter(item.Item.Info.Type))
                                {
                                    //Master.ReceiveChat("YEAH ITEM I CAN GAIN {" + item.Item.FriendlyName + "} " + item.Item.Info.Type.ToString(), ChatType.System);
                                    if (item.Item.Info.Grade >= ItemFilter.PickupGrade)
                                        Target = ob;
                                    shortcheck = false;
                                    return;
                                }
                            }
                            else
                            {
                                if (item.Gold > 0)
                                {
                                    if (!((PlayerObject)Master).CanGainGold(item.Gold)) continue;
                                    if (PetCompanions.IsPet(PetType) || ItemFilter.PetPickupAll || ItemFilter.PetPickupGold)
                                    {
                                        //Master.ReceiveChat("YEAH GOLD I CAN GAIN {" + item.Gold + "}", ChatType.System);
                                        Target = ob;
                                        shortcheck = false;
                                        return;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            shortcheck = false;
        }

        private bool FillTargetList(Point location)
        {
            int range = CreatureRules.SemiAutoPickupRange;

            TargetList.Clear();
            for (int d = 0; d <= range; d++)
            {
                for (int y = location.Y - d; y <= location.Y + d; y++)
                {
                    if (y < 0) continue;
                    if (y >= CurrentMap.Height) break;

                    for (int x = location.X - d; x <= location.X + d; x += Math.Abs(y - location.Y) == d ? 1 : d * 2)
                    {
                        if (x < 0) continue;
                        if (x >= CurrentMap.Width) break;

                        Cell cell = CurrentMap.GetCell(x, y);
                        if (!cell.Valid || cell.Objects == null) continue;

                        for (int i = 0; i < cell.Objects.Count; i++)
                        {
                            MapObject ob = cell.Objects[i];
                            if (ob == null) continue;
                            if (ob.Race != ObjectType.Item) continue;
                            if (ob.Owner != null && ob.Owner != this && ob.Owner != Master && !IsMasterGroupMember(ob.Owner)) continue;

                            ItemObject item = (ItemObject)ob;
                            if (item.ManuallyDroppedBy(Master as PlayerObject)) continue;
                            if (item.Item != null)
                            {
                                if (!((PlayerObject)Master).CanGainItem(item.Item)) continue;
                                if (CheckItemAgainstFilter(item.Item.Info.Type))
                                {
                                    if(item.Item.Info.Grade >= ItemFilter.PickupGrade)
                                        TargetList.Add(ob);
                                    break;
                                }
                            }
                            else
                            {
                                if (item.Gold > 0)
                                {
                                    if (!((PlayerObject)Master).CanGainGold(item.Gold)) continue;
                                    if (PetCompanions.IsPet(PetType) || ItemFilter.PetPickupAll || ItemFilter.PetPickupGold)
                                    {
                                        TargetList.Add(ob);
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            return (TargetList.Count > 0);
        }

        private void ProcessTargetList()
        {
            if (!DoTargetList) return;
            if (!CanAttack) return;
            if (TargetList.Count == 0)
            {
                DoTargetList = false;
                TargetListTargetClean = false;
                return;
            }

            bool remove = false;
            MapObject targ = TargetList[0];
            if (targ == null)
                remove = true;
            else
            {
                if (targ.CurrentMap != CurrentMap) remove = true;
                if (targ.Race != ObjectType.Item) remove = true;
                if (targ is ItemObject item && item.ManuallyDroppedBy(Master as PlayerObject)) remove = true;
                if (targ.Owner != null && targ.Owner != this && targ.Owner != Master && !IsMasterGroupMember(targ.Owner)) remove = true;
            }
            if (remove || TargetListTargetClean)
            {
                TargetList.RemoveAt(0);
                TargetListTargetClean = false;
                ProcessTargetList();//retry
                return;
            }

            Target = targ;

            if (Target.CurrentLocation == CurrentLocation || (!CheckAndMoveTo(Target.CurrentLocation) && Functions.InRange(CurrentLocation, Target.CurrentLocation, 1)))
            {
                DelayedAttack(500);

                if (Target == null)
                {
                    TargetList.RemoveAt(0);
                    if (TargetList.Count == 0)
                    {
                        DoTargetList = false;
                        TargetListTargetClean = false;
                        return;
                    }
                }
                return;
            }
        }

        private bool ReachablePickup(MapObject item)
        {
            if (unreachablePickups.TryGetValue(item.ObjectID, out var retry) && Envir.Time < retry) return false;
            if (Functions.InRange(CurrentLocation, item.CurrentLocation, 1) || companionPath.NextStep(this, item.CurrentLocation, Envir.Time) != null) return true;
            // 墙后的掉落短暂跳过，不能让一个不可达目标阻断其余物品。
            if (unreachablePickups.Count >= 64) unreachablePickups.Remove(unreachablePickups.MinBy(pair => pair.Value).Key);
            unreachablePickups[item.ObjectID] = Envir.Time + 2000;
            return false;
        }

        private bool CheckAndMoveTo(Point location)
        {
            if (CurrentLocation == location) return true;
            if (PetCompanions.IsPet(PetType))
            {
                var next = companionPath.NextStep(this, location, Envir.Time);
                if (next == null) return false;
                if (CanMove && Functions.MaxDistance(CurrentLocation, location) > 5)
                {
                    // 瞬移前重新检查整段路径，不能沿跨帧缓存越过刚关闭的通道。
                    var path = new Server.Helpers.FollowerPath();
                    if (path.NextStep(this, location, Envir.Time) != null && path.Arrival is Point arrival && Teleport(CurrentMap, arrival))
                    {
                        ActionTime = MoveTime = Envir.Time + 600;
                        return true;
                    }
                }
                return Walk(Functions.DirectionFromPoint(CurrentLocation, next.Value));
            }

            bool inRange = Functions.InRange(location, CurrentLocation, 1);

            if (inRange)
            {
                if (!CurrentMap.ValidPoint(location)) return false;
                Cell cell = CurrentMap.GetCell(location);
                if (cell.Objects != null)
                    for (int i = 0; i < cell.Objects.Count; i++)
                    {
                        MapObject ob = cell.Objects[i];
                        if (!ob.Blocking) continue;
                        return false;
                    }
            }

            MirDirection dir = Functions.DirectionFromPoint(CurrentLocation, location);

            if (Walk(dir)) return true;

            switch (Envir.Random.Next(2)) //No favour
            {
                case 0:
                    for (int i = 0; i < 7; i++)
                    {
                        dir = Functions.NextDir(dir);

                        if (Walk(dir)) return true;
                    }
                    break;
                default:
                    for (int i = 0; i < 7; i++)
                    {
                        dir = Functions.PreviousDir(dir);

                        if (Walk(dir)) return true;
                    }
                    break;
            }
            return false;
        }

        protected override void Attack()
        {
            bool singleitem = CurrentPickupMode == IntelligentCreaturePickupMode.SemiAutomatic ? true : false;
            PickupAllItems(Target.CurrentLocation);

            if (Target.CurrentLocation != CurrentLocation)
                Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);
            if (!PetCompanions.IsPet(PetType)) Broadcast(new S.ObjectAttack { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation });

            Target = null;

            ActionTime = Envir.Time + (PetCompanions.IsPet(PetType) ? PetCompanions.PickupMilliseconds(PetType) : 300);
            AttackTime = Envir.Time + (PetCompanions.IsPet(PetType) ? PetCompanions.PickupMilliseconds(PetType) : AttackSpeed);

            DecreaseFullness(1);//use some food for operation
            IncreasePearlProduction();
        }

        private bool DelayedAttack(long delay)
        {
            DelayedPickup(delay);

            if (Target.CurrentLocation != CurrentLocation)
                Direction = Functions.DirectionFromPoint(CurrentLocation, Target.CurrentLocation);
            if (!PetCompanions.IsPet(PetType)) Broadcast(new S.ObjectAttack { ObjectID = ObjectID, Direction = Direction, Location = CurrentLocation });

            ActionTime = Envir.Time + (PetCompanions.IsPet(PetType) ? PetCompanions.PickupMilliseconds(PetType) : 300);
            AttackTime = Envir.Time + (PetCompanions.IsPet(PetType) ? PetCompanions.PickupMilliseconds(PetType) : AttackSpeed);

            DecreaseFullness(1);//use some food for operation
            IncreasePearlProduction();
            return true;
        }

        public void DelayedPickup(long delay)
        {
            DelayedpickupTicker = Envir.Time + delay;
            DoDelayedPickup = true;
        }

        public void PickupAllItems(Point location)
        {
            if (Dead || Master is not PlayerObject owner || owner.Dead || owner.CurrentMap != CurrentMap || owner.TradePartner != null || owner.ItemRentalPartner != null) return;
            if (!Functions.InRange(location, CurrentLocation, 1) || !Functions.InRange(location, owner.CurrentLocation, Globals.DataRange)) return;

            if (!CurrentMap.ValidPoint(location)) return;
            Cell cell = CurrentMap.GetCell(location);
            if (cell.Objects == null) return;


            int count = cell.Objects.Count;

            for (int i = 0; i < count; i++)
            {
                PickUpItem(location);
            }
        }

        public void PickUpItem(Point location)
        {
            if (Dead || Master is not PlayerObject owner || owner.Dead || owner.CurrentMap != CurrentMap || owner.TradePartner != null || owner.ItemRentalPartner != null) return;
            if (!Functions.InRange(location, CurrentLocation, 1) || !Functions.InRange(location, owner.CurrentLocation, Globals.DataRange)) return;

            if (!CurrentMap.ValidPoint(location)) return;
            Cell cell = CurrentMap.GetCell(location);
            if (cell.Objects == null) return;
            for (int i = 0; i < cell.Objects.Count; i++)
            {
                MapObject ob = cell.Objects[i];
                if (ob == null) continue;
                if (ob.Race != ObjectType.Item) continue;
                if (ob.Owner != null && ob.Owner != this && ob.Owner != Master && !IsMasterGroupMember(ob.Owner)) continue;

                ItemObject item = (ItemObject)ob;
                if (item == null) continue;
                if (item.ManuallyDroppedBy(Master as PlayerObject)) continue;
                if (item.Item != null)
                {
                    if (!((PlayerObject)Master).CanGainItem(item.Item)) continue;

                    if (item.Item.Info.ShowGroupPickup && IsMasterGroupMember(Master))
                        for (int j = 0; j < Master.GroupMembers.Count; j++)
                            Master.GroupMembers[j].ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FriendlyPickedUpItem), Name, item.Item.FriendlyName), ChatType.Hint);

                    if (item.Item.Info.Grade == ItemGrade.Mythical || item.Item.Info.Grade == ItemGrade.Legendary || item.Item.Info.Grade == ItemGrade.Heroic)
                    {
                        Master.ReceiveChat(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.PetPickedUp), item.Item.FriendlyName), ChatType.Hint);
                        ((PlayerObject)Master).Enqueue(new S.IntelligentCreaturePickup { ObjectID = ObjectID });
                    }

                    ((PlayerObject)Master).GainItem(item.Item);
                    CurrentMap.RemoveObject(ob);
                    ob.Despawn();
                    return;
                }
                else
                {
                    if (ob == null) continue;
                    if (!((PlayerObject)Master).CanGainGold(item.Gold)) continue;
                    ((PlayerObject)Master).GainGold(item.Gold);
                    CurrentMap.RemoveObject(ob);
                    ob.Despawn();
                    return;
                }
            }
        }

        private bool CheckItemAgainstFilter(ItemType iType)
        {
            //dont use this method to check for gold.
            //instaid just do a simple check like -->>      if (PetCompanions.IsPet(PetType) || ItemFilter.PetPickupAll || ItemFilter.PetPickupGold)
            if (PetCompanions.IsPet(PetType) || ItemFilter.PetPickupAll) return true;

            switch (iType)
            {
                case ItemType.Nothing:// <---- im not sure if any item will ever hold this ItemType but better to prevent then cure
                    return false;
                case ItemType.Weapon:
                    return ItemFilter.PetPickupWeapons;
                case ItemType.Armour:
                    return ItemFilter.PetPickupArmours;
                case ItemType.Helmet:
                    return ItemFilter.PetPickupHelmets;
                case ItemType.Boots:
                    return ItemFilter.PetPickupBoots;
                case ItemType.Belt:
                    return ItemFilter.PetPickupBelts;
                case ItemType.Necklace:
                case ItemType.Bracelet:
                case ItemType.Ring:
                    return ItemFilter.PetPickupAccessories;
                default:
                    return ItemFilter.PetPickupOthers;
            }
        }

        public void ManualPickup(bool mousemode, Point atLocation)
        {
            if (!PetCompanions.IsPet(PetType) && Fullness < CreatureRules.MinimalFullness) return;

            if (CreatureRules.MousePickupEnabled && mousemode)
            {
                FillTargetList(atLocation);
                DoTargetList = true;
                return;
            }

            if (!mousemode && CreatureRules.SemiAutoPickupEnabled && CurrentPickupMode == IntelligentCreaturePickupMode.SemiAutomatic)
            {
                FillTargetList(CurrentLocation);
                DoTargetList = true;
                return;
            }
        }

        public void IncreaseFullness(int amount)
        {
            if (Fullness >= 10000) return;
            FullnessTicker = Envir.Time + FullnessDelay;
            Fullness += amount;
            if (Fullness < CreatureRules.MinimalFullness) CreatureSay(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PetHmmm));
            else CreatureSay(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PetBurp));
            if (Fullness > 10000) Fullness = 10000;
        }

        public void DecreaseFullness(int amount)
        {
            if (PetCompanions.IsPet(PetType) || Fullness <= 0 || MaintainfoodTime > 0) return;

            if (Envir.Time > FullnessTicker)
            {
                FullnessTicker = Envir.Time + FullnessDelay;
                Fullness -= amount;
                if (Fullness < 0) Fullness = 0;
                if (Fullness < CreatureRules.MinimalFullness) CreatureTimedSay(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PetHungry));
            }
        }

        public void IncreasePearlProduction()
        {
            if (PetCompanions.IsPet(PetType)) return;
            PearlTicker++;

            if (PearlTicker >= PearlProduceCount)
            {
                if (Master != null)
                {
                    ((PlayerObject)Master).IntelligentCreatureProducePearl();
                }

                PearlTicker = 0;
            }
        }

        public void ProcessBlackStoneProduction()
        {
            if (!CreatureRules.CanProduceBlackStone) return;

            BlackstoneTime++;

            if (BlackstoneTime >= BlackstoneProduceTime)
            {
                if (Master != null)
                {
                    ((PlayerObject)Master).IntelligentCreatureProduceBlackStone();
                }

                BlackstoneTime = 0;
            }
        }

        public void ProcessMaintainFoodBuff()
        {
            if (MaintainfoodTime > 0)
            {
                MaintainfoodTime--;

                if (MaintainfoodTime < 0)
                {
                    MaintainfoodTime = 0;
                }
            }
        }

        public void CreatureTimedSay(string message)
        {
            if (Envir.Time > TimedSayTicker)
            {
                CreatureSay(message);
                TimedSayTicker = Envir.Time + TimedSayDelay;
            }
        }

        public void CreatureSay(string message)
        {
            if (Master != null)
            {
                message = String.Format("{0}:{1}", CustomName, message);
                ((PlayerObject)Master).IntelligentCreatureSay(PetType, message);
            }
        }

        public override void ReceiveChat(string text, ChatType type)
        {
            if (type == ChatType.WhisperIn) CreatureSay(GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.PetWhat));
        }

        public override bool IsAttackTarget(HumanObject attacker)
        {
            return false;
        }
        public override bool IsAttackTarget(MonsterObject attacker)
        {
            return false;
        }
        public override bool IsFriendlyTarget(HumanObject ally)
        {
            return true;
        }
        public override bool IsFriendlyTarget(MonsterObject ally)
        {
            return true;
        }
        public override int Attacked(HumanObject attacker, int damage, DefenceType type = DefenceType.ACAgility, bool damageWeapon = true)
        {
            return 0;
        }
        public override int Attacked(MonsterObject attacker, int damage, DefenceType type = DefenceType.ACAgility)
        {
            return 0;
        }

        public override int Struck(int damage, DefenceType type = DefenceType.ACAgility)
        {
            return 0;
        }

        public override void ApplyPoison(Poison p, MapObject Caster = null, bool NoResist = false, bool ignoreDefence = true)
        {
            //FindTarget();
        }

        private bool IsMasterGroupMember(MapObject player)
        {
            if (player.Race != ObjectType.Player || Master == null) return false;
            return ((PlayerObject)Master).GroupMembers != null && ((PlayerObject)Master).GroupMembers.Contains((PlayerObject)player);
        }


        public override void Spawned()
        {
            base.Spawned();
            Summoned = true;
            FullnessTicker = Envir.Time + FullnessDelay;
            AnimvariantTicker = Envir.Time + AnimvariantDelay;
        }

        public override void Die()
        {
            if (Dead) return;

            base.Die();

            if (Dead)
            {
                CurrentMap.RemoveObject(this);
                Despawn();
                return;
            }
        }

        public override Packet GetInfo()
        {
            var packet=(S.ObjectMonster)base.GetInfo();
            packet.Extra = Summoned;
            return packet;
        }
    }
}
