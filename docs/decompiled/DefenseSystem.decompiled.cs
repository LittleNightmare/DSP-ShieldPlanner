using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class DefenseSystem
{
	public PlanetData planet;

	public PlanetFactory factory;

	public SpaceSector spaceSector;

	public DataPool<TurretComponent> turrets;

	public DataPool<BeaconComponent> beacons;

	public DataPool<FieldGeneratorComponent> fieldGenerators;

	public ObjectPool<BattleBaseComponent> battleBases;

	public TimedSkillTarget[] globalTargets;

	public HashSet<int> spaceUniqueGlobalTargets;

	public int localGlobalTargetCursor;

	public int otherGlobalTargetCursor;

	public int engagingGaussCount;

	public int engagingLaserCount;

	public int engagingCannonCount;

	public int engagingMissileCount;

	public int engagingPlasmaCount;

	public int engagingLocalPlasmaCount;

	public int engagingTurretTotalCount;

	public bool turretEnableDefenseSpace;

	public int incomingSupernovaTime;

	public readonly object incoming_supernova_time_lock = new object();

	public int turretSearchPairCount;

	public TurretSearchPair[] turretSearchPairs;

	public List<int> matchHiveLevel0;

	private const double HIVE_LEVEL_0_RANGE = 13000.0;

	public const int INCOMING_SUPERNOVA_THRESHOLD = 300;

	public DefenseSystem(PlanetData _planet)
	{
		planet = _planet;
		factory = planet.factory;
		spaceSector = factory.sector;
		turrets = new DataPool<TurretComponent>();
		beacons = new DataPool<BeaconComponent>();
		fieldGenerators = new DataPool<FieldGeneratorComponent>();
		battleBases = new ObjectPool<BattleBaseComponent>();
		SetGlobalTargetsCapacity(8);
		spaceUniqueGlobalTargets = new HashSet<int>();
		localGlobalTargetCursor = 0;
		otherGlobalTargetCursor = 0;
		turrets.Reset();
		beacons.Reset();
		fieldGenerators.Reset();
		fieldGenerators.SetCapacity(81);
		battleBases.Reset();
		matchHiveLevel0 = new List<int>();
	}

	public DefenseSystem(PlanetData _planet, bool import)
	{
		planet = _planet;
		factory = planet.factory;
		spaceSector = factory.sector;
		turrets = new DataPool<TurretComponent>();
		beacons = new DataPool<BeaconComponent>();
		fieldGenerators = new DataPool<FieldGeneratorComponent>();
		battleBases = new ObjectPool<BattleBaseComponent>();
		spaceUniqueGlobalTargets = new HashSet<int>();
		matchHiveLevel0 = new List<int>();
	}

	public void Free()
	{
		if (turrets != null)
		{
			turrets.Free();
			turrets = null;
		}
		if (beacons != null)
		{
			beacons.Free();
			beacons = null;
		}
		if (fieldGenerators != null)
		{
			fieldGenerators.Free();
			fieldGenerators = null;
		}
		if (battleBases != null)
		{
			battleBases.Free();
			battleBases = null;
		}
		if (globalTargets != null)
		{
			localGlobalTargetCursor = 0;
			otherGlobalTargetCursor = 0;
			spaceUniqueGlobalTargets.Clear();
			spaceUniqueGlobalTargets = null;
			globalTargets = null;
		}
		engagingGaussCount = 0;
		engagingLaserCount = 0;
		engagingCannonCount = 0;
		engagingMissileCount = 0;
		engagingPlasmaCount = 0;
		engagingLocalPlasmaCount = 0;
		engagingTurretTotalCount = 0;
		turretEnableDefenseSpace = false;
		planet = null;
		factory = null;
		spaceSector = null;
		turretSearchPairCount = 0;
		turretSearchPairs = null;
		matchHiveLevel0 = null;
	}

	public void Export(BinaryWriter w)
	{
		w.Write(2);
		turrets.Export(w);
		beacons.Export(w);
		fieldGenerators.Export(w);
		battleBases.Export(w);
		w.Write(localGlobalTargetCursor);
		w.Write(otherGlobalTargetCursor);
		for (int i = 0; i < otherGlobalTargetCursor; i++)
		{
			globalTargets[i].Export(w);
		}
		if (turrets.count > 0)
		{
			w.Write(engagingGaussCount);
			w.Write(engagingLaserCount);
			w.Write(engagingCannonCount);
			w.Write(engagingMissileCount);
			w.Write(engagingPlasmaCount);
			w.Write(engagingLocalPlasmaCount);
			w.Write(engagingTurretTotalCount);
			w.Write(turretEnableDefenseSpace);
		}
	}

	public void Import(BinaryReader r)
	{
		int num = r.ReadInt32();
		turrets.Import(r);
		AfterTurretsImport();
		beacons.Import(r);
		fieldGenerators.Import(r);
		battleBases.Import(r);
		AfterBattleBaseImport();
		if (num >= 1)
		{
			localGlobalTargetCursor = r.ReadInt32();
			otherGlobalTargetCursor = r.ReadInt32();
			int num2 = otherGlobalTargetCursor;
			int num3 = 8;
			int num4 = 21;
			while (num2 > num3 && num4 > 0)
			{
				num3 *= 2;
				num4--;
			}
			SetGlobalTargetsCapacity(num3);
			for (int i = 0; i < num2; i++)
			{
				globalTargets[i].Import(r, planet.astroId);
			}
		}
		else
		{
			int num5 = r.ReadInt32();
			int num6 = 8;
			int num7 = 21;
			while (num5 > num6 && num7 > 0)
			{
				num6 *= 2;
				num7--;
			}
			SetGlobalTargetsCapacity(num6);
			for (int j = 0; j < num5; j++)
			{
				globalTargets[j].Import(r, planet.astroId);
			}
		}
		if (factory.gameData.patch < 14)
		{
			Array.Clear(globalTargets, 0, globalTargets.Length);
			localGlobalTargetCursor = 0;
			otherGlobalTargetCursor = 0;
		}
		if (turrets.count > 0)
		{
			engagingGaussCount = r.ReadInt32();
			engagingLaserCount = r.ReadInt32();
			engagingCannonCount = r.ReadInt32();
			engagingMissileCount = r.ReadInt32();
			engagingPlasmaCount = r.ReadInt32();
			if (num >= 2)
			{
				engagingLocalPlasmaCount = r.ReadInt32();
			}
			engagingTurretTotalCount = r.ReadInt32();
			turretEnableDefenseSpace = r.ReadBoolean();
		}
	}

	public int NewTurretComponent(int entityId, PrefabDesc desc)
	{
		ref TurretComponent reference = ref turrets.Add();
		reference.entityId = entityId;
		reference.target.type = ETargetType.Enemy;
		reference.activeSearch = true;
		reference.type = desc.turretType;
		reference.ammoType = desc.turretAmmoType;
		reference.vsSettings = (reference.vsCaps = desc.turretVSCaps);
		if ((reference.vsCaps & VSLayerMask.OrbitAndSpace) == VSLayerMask.OrbitAndSpace)
		{
			reference.vsSettings &= VSLayerMask.GroundAndAirAndSpace;
		}
		else if (reference.type == ETurretType.Cannon)
		{
			reference.vsSettings &= VSLayerMask.CannonDefaultSetting;
		}
		else if (reference.type == ETurretType.LocalPlasma)
		{
			reference.vsSettings &= VSLayerMask.CannonDefaultSetting;
		}
		reference.localTargetDir = (reference.localDir = desc.turretDefaultDir);
		ref EntityData reference2 = ref factory.entityPool[entityId];
		reference.pcId = reference2.powerConId;
		reference.muzzleWPos = reference.CalculateMuzzleWorldPosition(desc.turretMuzzleY, ref reference2);
		if (reference.type == ETurretType.Laser)
		{
			reference.bulletCount = 1;
		}
		reference2.turretId = reference.id;
		if (factory.planet.factoryLoaded)
		{
			factory.planet.factoryModel.RefreshTurrets();
		}
		MatchTurretPair(ref reference);
		return reference.id;
	}

	public void RemoveTurretComponent(int id)
	{
		turrets.buffer[id].BeforeRemove(spaceSector.skillSystem);
		turrets.Remove(id);
		if (id != 0 && factory.planet.factoryLoaded)
		{
			factory.planet.factoryModel.RefreshTurrets();
		}
		RefreshTurretSearchPair();
	}

	public void AfterTurretsImport()
	{
		EntityData[] entityPool = factory.entityPool;
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			ref TurretComponent reference = ref buffer[i];
			if (reference.id == i)
			{
				reference.muzzleWPos = reference.CalculateMuzzleWorldPosition(PlanetFactory.PrefabDescByModelIndex[entityPool[reference.entityId].modelIndex].turretMuzzleY, ref entityPool[reference.entityId]);
				reference.lastTotalKillCount = reference.totalKillCount;
				MatchTurretPair(ref reference);
			}
		}
	}

	public int NewBeaconComponent(int entityId, PrefabDesc desc)
	{
		ref BeaconComponent reference = ref beacons.Add();
		reference.entityId = entityId;
		factory.entityPool[entityId].beaconId = reference.id;
		reference.pnId = factory.entityPool[entityId].powerNodeId;
		return reference.id;
	}

	public void RemoveBeaconComponent(int id)
	{
		beacons.Remove(id);
	}

	public int NewFieldGeneratorComponent(int entityId, PrefabDesc desc)
	{
		ref FieldGeneratorComponent reference = ref fieldGenerators.Add();
		reference.entityId = entityId;
		ref EntityData reference2 = ref factory.entityPool[entityId];
		reference.pcId = reference2.powerConId;
		reference.holder.x = reference2.pos.x;
		reference.holder.y = reference2.pos.y;
		reference.holder.z = reference2.pos.z;
		reference.energy = 0L;
		reference.energyCapacity = desc.fieldGenEnergyCapacity;
		reference.energyRequire0 = desc.fieldGenEnergyRequire0;
		reference.energyRequire1 = desc.fieldGenEnergyRequire1;
		reference2.fieldGenId = reference.id;
		factory.planetATField.SetPhysicsChangeSensitivity(10000f);
		return reference.id;
	}

	public void RemoveFieldGeneratorComponent(int id)
	{
		fieldGenerators.Remove(id);
		factory.planetATField.SetPhysicsChangeSensitivity(10000f);
	}

	public int NewBattleBaseComponent(int entityId, PrefabDesc desc)
	{
		BattleBaseComponent battleBaseComponent = battleBases.Add();
		battleBaseComponent.Init(entityId, desc, factory);
		factory.entityPool[entityId].battleBaseId = battleBaseComponent.id;
		return battleBaseComponent.id;
	}

	public void RemoveBattleBaseComponent(int id)
	{
		battleBases.buffer[id]?.Free();
		battleBases.Remove(id);
	}

	public void AfterBattleBaseImport()
	{
		int cursor = battleBases.cursor;
		BattleBaseComponent[] buffer = battleBases.buffer;
		for (int i = 1; i < cursor; i++)
		{
			BattleBaseComponent battleBaseComponent = buffer[i];
			if (battleBaseComponent != null && battleBaseComponent.id == i)
			{
				battleBaseComponent.storage = factory.factoryStorage.storagePool[battleBaseComponent.storageId];
				battleBaseComponent.combatModule = factory.combatGroundSystem.combatModules.buffer[battleBaseComponent.combatModuleId];
				battleBaseComponent.history = factory.gameData.history;
			}
		}
	}

	public void TakeBackItems_BattleBase(Player player, int battleBaseId)
	{
		if (battleBaseId == 0 || player == null)
		{
			return;
		}
		BattleBaseComponent battleBaseComponent = battleBases.buffer[battleBaseId];
		if (battleBaseComponent == null || battleBaseComponent.id != battleBaseId)
		{
			return;
		}
		CombatModuleComponent combatModule = battleBaseComponent.combatModule;
		if (combatModule == null || combatModule.moduleFleets[0].fleetId > 0)
		{
			return;
		}
		ModuleFighter[] fighters = combatModule.moduleFleets[0].fighters;
		for (int i = 0; i < fighters.Length; i++)
		{
			if (fighters[i].itemId > 0 && fighters[i].count > 0)
			{
				int num = player.TryAddItemToPackage(fighters[i].itemId, fighters[i].count, 0, throwTrash: true, battleBaseComponent.entityId);
				if (num > 0)
				{
					UIItemup.Up(fighters[i].itemId, num);
				}
				fighters[i].count = 0;
				fighters[i].itemId = 0;
			}
		}
	}

	public bool TryTakeBackItems_BattleBase(StorageComponent package, int battleBaseId)
	{
		if (battleBaseId == 0)
		{
			return false;
		}
		if (package == null)
		{
			return false;
		}
		BattleBaseComponent battleBaseComponent = battleBases.buffer[battleBaseId];
		if (battleBaseComponent == null || battleBaseComponent.id != battleBaseId)
		{
			return false;
		}
		CombatModuleComponent combatModule = battleBaseComponent.combatModule;
		if (combatModule == null || combatModule.moduleFleets[0].fleetId > 0)
		{
			return true;
		}
		StorageComponent storageComponent = new StorageComponent(package.size);
		Array.Copy(package.grids, storageComponent.grids, package.size);
		int num = 0;
		int num2 = 0;
		ModuleFighter[] fighters = combatModule.moduleFleets[0].fighters;
		for (int i = 0; i < fighters.Length; i++)
		{
			if (fighters[i].itemId > 0 && fighters[i].count > 0)
			{
				num += storageComponent.AddItemStacked(fighters[i].itemId, fighters[i].count, 0, out var _);
				num2 += fighters[i].count;
			}
		}
		return num == num2;
	}

	public void ThrowItems_BattleBase(int battleBaseId, float dropRate)
	{
		if (battleBaseId == 0)
		{
			return;
		}
		BattleBaseComponent battleBaseComponent = battleBases.buffer[battleBaseId];
		if (battleBaseComponent == null || battleBaseComponent.id != battleBaseId)
		{
			return;
		}
		CombatModuleComponent combatModule = battleBaseComponent.combatModule;
		if (combatModule == null || combatModule.moduleFleets[0].fleetId > 0)
		{
			return;
		}
		TrashSystem trashSystem = GameMain.data.trashSystem;
		ModuleFighter[] fighters = combatModule.moduleFleets[0].fighters;
		for (int i = 0; i < fighters.Length; i++)
		{
			float num = UnityEngine.Random.Range(0f, 1f);
			ref ModuleFighter reference = ref fighters[i];
			if (dropRate >= num && reference.count > 0 && reference.itemId > 0)
			{
				trashSystem.AddTrashOnPlanet(reference.itemId, reference.count, 0, battleBaseComponent.entityId, planet);
				reference.count = 0;
				reference.itemId = 0;
			}
		}
	}

	public void ClearItems_BattleBase(int battleBaseId)
	{
		if (battleBaseId == 0)
		{
			return;
		}
		BattleBaseComponent battleBaseComponent = battleBases.buffer[battleBaseId];
		if (battleBaseComponent == null || battleBaseComponent.id != battleBaseId)
		{
			return;
		}
		CombatModuleComponent combatModule = battleBaseComponent.combatModule;
		if (combatModule == null || combatModule.moduleFleets[0].fleetId > 0)
		{
			return;
		}
		ModuleFighter[] fighters = combatModule.moduleFleets[0].fighters;
		for (int i = 0; i < fighters.Length; i++)
		{
			if (fighters[i].itemId > 0 && fighters[i].count > 0)
			{
				fighters[i].count = 0;
				fighters[i].itemId = 0;
			}
		}
	}

	public void GameTickBeforePower(long time)
	{
		PowerSystem powerSystem = factory.powerSystem;
		float[] networkServes = powerSystem.networkServes;
		PowerConsumerComponent[] consumerPool = powerSystem.consumerPool;
		PowerNetwork[] netPool = powerSystem.netPool;
		PlanetATField planetATField = factory.planetATField;
		planetATField.atFieldRechargeCurrent = 0L;
		planetATField.UpdateFillDemandRatio();
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			if (buffer[i].id == i)
			{
				float power = networkServes[consumerPool[buffer[i].pcId].networkId];
				buffer[i].SetPCState(consumerPool, power);
			}
		}
		int cursor2 = fieldGenerators.cursor;
		FieldGeneratorComponent[] buffer2 = fieldGenerators.buffer;
		for (int j = 1; j < cursor2; j++)
		{
			if (buffer2[j].id == j)
			{
				int networkId = consumerPool[buffer2[j].pcId].networkId;
				_ = networkServes[networkId];
				buffer2[j].SetPCState(consumerPool);
				PowerNetwork powerNetwork = netPool[networkId];
				powerNetwork.exportDemandRatio = 1.0 - (1.0 - powerNetwork.exportDemandRatio) * (1.0 - planetATField.fillDemandRatio);
			}
		}
		int cursor3 = battleBases.cursor;
		BattleBaseComponent[] buffer3 = battleBases.buffer;
		for (int k = 1; k < cursor3; k++)
		{
			if (buffer3[k] != null && buffer3[k].id == k)
			{
				buffer3[k].SetPCState(consumerPool);
			}
		}
	}

	public void ParallelGameTickBeforePower(long time, int _usedThreadCnt, int _curThreadIdx, int _minimumMissionCnt)
	{
		PowerSystem powerSystem = factory.powerSystem;
		float[] networkServes = powerSystem.networkServes;
		PowerConsumerComponent[] consumerPool = powerSystem.consumerPool;
		PowerNetwork[] netPool = powerSystem.netPool;
		PlanetATField planetATField = factory.planetATField;
		planetATField.atFieldRechargeCurrent = 0L;
		planetATField.UpdateFillDemandRatio();
		if (ParallelUtils.CalculateWorkSegmentOldFunction(1, turrets.cursor - 1, _usedThreadCnt, _curThreadIdx, _minimumMissionCnt, out var _start, out var _end))
		{
			TurretComponent[] buffer = turrets.buffer;
			for (int i = _start; i < _end; i++)
			{
				if (buffer[i].id == i)
				{
					float power = networkServes[consumerPool[buffer[i].pcId].networkId];
					buffer[i].SetPCState(consumerPool, power);
				}
			}
		}
		if (ParallelUtils.CalculateWorkSegmentOldFunction(1, fieldGenerators.cursor - 1, _usedThreadCnt, _curThreadIdx, _minimumMissionCnt, out var _start2, out var _end2))
		{
			FieldGeneratorComponent[] buffer2 = fieldGenerators.buffer;
			for (int j = _start2; j < _end2; j++)
			{
				if (buffer2[j].id == j)
				{
					int networkId = consumerPool[buffer2[j].pcId].networkId;
					_ = networkServes[networkId];
					buffer2[j].SetPCState(consumerPool);
					PowerNetwork powerNetwork = netPool[networkId];
					lock (planetATField)
					{
						powerNetwork.exportDemandRatio = 1.0 - (1.0 - powerNetwork.exportDemandRatio) * (1.0 - planetATField.fillDemandRatio);
					}
				}
			}
		}
		if (!ParallelUtils.CalculateWorkSegmentOldFunction(1, battleBases.cursor - 1, _usedThreadCnt, _curThreadIdx, _minimumMissionCnt, out var _start3, out var _end3))
		{
			return;
		}
		BattleBaseComponent[] buffer3 = battleBases.buffer;
		for (int k = _start3; k < _end3; k++)
		{
			if (buffer3[k] != null && buffer3[k].id == k)
			{
				buffer3[k].SetPCState(consumerPool);
			}
		}
	}

	public void GameTick(long tick, bool isActive)
	{
		GameHistoryData history = GameMain.history;
		int[] productRegister = GameMain.statistics.production.factoryStatPool[factory.index].productRegister;
		PowerSystem powerSystem = factory.powerSystem;
		float[] networkServes = powerSystem.networkServes;
		PowerConsumerComponent[] consumerPool = powerSystem.consumerPool;
		PowerNodeComponent[] nodePool = powerSystem.nodePool;
		EntityData[] entityPool = factory.entityPool;
		AnimData[] entityAnimPool = factory.entityAnimPool;
		SignData[] entitySignPool = factory.entitySignPool;
		ref CombatSettings combatSettings = ref history.combatSettings;
		VectorLF3 relativePos = factory.gameData.relativePos;
		Quaternion relativeRot = factory.gameData.relativeRot;
		TrashSystem trashSystem = factory.gameData.trashSystem;
		bool flag = trashSystem.trashCount > 0;
		float dt = 1f / 60f;
		UpdateMatchSpaceEnemies();
		if (beacons.count > 0)
		{
			DeepProfiler.BeginSample(DPEntry.Beacon, -1, factory.planetId);
			EAggressiveLevel aggressiveLevel = combatSettings.aggressiveLevel;
			int cursor = beacons.cursor;
			BeaconComponent[] buffer = beacons.buffer;
			for (int i = 1; i < cursor; i++)
			{
				ref BeaconComponent reference = ref buffer[i];
				if (reference.id == i)
				{
					float power = networkServes[nodePool[reference.pnId].networkId];
					PrefabDesc pdesc = PlanetFactory.PrefabDescByModelIndex[entityPool[reference.entityId].modelIndex];
					reference.GameTick(factory, pdesc, aggressiveLevel, power, tick);
					if (reference.DeterminActiveEnemyUnits(isSpace: false, tick))
					{
						reference.ActiveEnemyUnits_Ground(factory, pdesc);
					}
					if (reference.DeterminActiveEnemyUnits(isSpace: true, tick))
					{
						reference.ActiveEnemyUnits_Space(factory, pdesc);
					}
				}
			}
			DeepProfiler.EndSample(-1, -2L);
		}
		bool flag2 = false;
		for (int num = localGlobalTargetCursor - 1; num >= 0; num--)
		{
			globalTargets[num].lifeTick--;
			if (globalTargets[num].lifeTick <= 0)
			{
				RemoveGlobalTargets(num);
				flag2 = true;
			}
		}
		if (flag2)
		{
			ArrangeGlobalTargets();
		}
		UpdateSpaceUniqueGlobalTargets();
		UpdateOtherGlobalTargets();
		engagingGaussCount = 0;
		engagingLaserCount = 0;
		engagingCannonCount = 0;
		engagingMissileCount = 0;
		engagingPlasmaCount = 0;
		engagingLocalPlasmaCount = 0;
		engagingTurretTotalCount = 0;
		turretEnableDefenseSpace = false;
		incomingSupernovaTime = 300;
		if (fieldGenerators.count > 0)
		{
			DeepProfiler.BeginSample(DPEntry.PlanetATFieldGenerator, -1, factory.planetId);
			int cursor2 = fieldGenerators.cursor;
			FieldGeneratorComponent[] buffer2 = fieldGenerators.buffer;
			for (int j = 1; j < cursor2; j++)
			{
				ref FieldGeneratorComponent reference2 = ref buffer2[j];
				if (reference2.id != j)
				{
					continue;
				}
				int entityId = reference2.entityId;
				ref PowerConsumerComponent reference3 = ref consumerPool[reference2.pcId];
				float num2 = networkServes[reference3.networkId];
				reference2.InternalUpdate(factory, num2, ref reference3, ref entityAnimPool[reference2.entityId]);
				if (entitySignPool[entityId].signType == 0 || entitySignPool[entityId].signType > 3)
				{
					double num3 = reference2.fieldHolding * 0.699999988079071 + 0.3;
					if (num3 < 0.3001)
					{
						num3 = 0.0;
					}
					else if (num3 > 0.99999)
					{
						num3 = 1.0;
					}
					entitySignPool[entityId].signType = ((num3 < 0.9999) ? ((num3 < 0.3001) ? 15u : 16u) : 0u);
				}
				if (factory.planetATField.energy <= 1)
				{
					entitySignPool[entityId].signType = 17u;
				}
			}
			DeepProfiler.EndSample(-1, -2L);
		}
		if (battleBases.count <= 0)
		{
			return;
		}
		DeepProfiler.BeginSample(DPEntry.BattleBase, -1, factory.planetId);
		int num4 = (int)(tick % 4);
		int cursor3 = battleBases.cursor;
		BattleBaseComponent[] buffer3 = battleBases.buffer;
		for (int k = 1; k < cursor3; k++)
		{
			BattleBaseComponent battleBaseComponent = buffer3[k];
			if (battleBaseComponent != null && battleBaseComponent.id == k)
			{
				float power2 = networkServes[consumerPool[battleBaseComponent.pcId].networkId];
				battleBaseComponent.InternalUpdate(dt, factory, power2, ref entityAnimPool[battleBaseComponent.entityId]);
				if (flag && battleBaseComponent.autoPickEnabled && battleBaseComponent.energy > 0 && (long)k % 4L == num4)
				{
					battleBaseComponent.AutoPickTrash(factory, trashSystem, tick, ref relativePos, ref relativeRot, productRegister);
				}
			}
		}
		DeepProfiler.EndSample(-1, -2L);
	}

	public void GameTick_Turret(long tick)
	{
		GameHistoryData history = GameMain.history;
		int[] consumeRegister = GameMain.statistics.production.factoryStatPool[factory.index].consumeRegister;
		PowerSystem powerSystem = factory.powerSystem;
		SkillSystem skillSystem = spaceSector.skillSystem;
		float[] networkServes = powerSystem.networkServes;
		PowerConsumerComponent[] consumerPool = powerSystem.consumerPool;
		EntityData[] entityPool = factory.entityPool;
		AnimData[] entityAnimPool = factory.entityAnimPool;
		EnemyData[] enemyPool = spaceSector.enemyPool;
		SignData[] entitySignPool = factory.entitySignPool;
		CombatUpgradeData combatUpgradeData = default(CombatUpgradeData);
		history.GetCombatUpgradeData(ref combatUpgradeData);
		float num = 1f / 60f;
		int num2 = 10000;
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		if (turrets.count > 0)
		{
			DeepProfiler.BeginSample(DPEntry.Turret, -1, factory.planetId);
			for (int i = 1; i < cursor; i++)
			{
				ref TurretComponent reference = ref buffer[i];
				if (reference.id != i)
				{
					continue;
				}
				float num3 = networkServes[consumerPool[reference.pcId].networkId];
				PrefabDesc prefabDesc = PlanetFactory.PrefabDescByModelIndex[entityPool[reference.entityId].modelIndex];
				reference.InternalUpdate(tick, num3, factory, skillSystem, prefabDesc, multithreaded: false);
				reference.Aim(factory, enemyPool, prefabDesc, num3);
				reference.Shoot(factory, enemyPool, prefabDesc, consumeRegister, num3, tick, ref combatUpgradeData);
				if (reference.supernovaTick < 0)
				{
					int num4 = -reference.supernovaTick;
					if (num4 < num2)
					{
						num2 = num4;
					}
				}
				if (reference.isLockingTarget)
				{
					switch (reference.type)
					{
					case ETurretType.Gauss:
						engagingGaussCount++;
						break;
					case ETurretType.Laser:
						engagingLaserCount++;
						break;
					case ETurretType.Cannon:
						engagingCannonCount++;
						break;
					case ETurretType.Plasma:
						engagingPlasmaCount++;
						break;
					case ETurretType.Missile:
						engagingMissileCount++;
						break;
					case ETurretType.LocalPlasma:
						engagingLocalPlasmaCount++;
						break;
					}
				}
				VSLayerMask num5 = reference.vsCaps & reference.vsSettings;
				if ((int)(num5 & VSLayerMask.OrbitAndSpace) > 0)
				{
					turretEnableDefenseSpace = true;
					if (reference.DeterminActiveEnemyUnits(isSpace: true, tick))
					{
						reference.ActiveEnemyUnits_Space(factory, prefabDesc);
					}
				}
				if ((int)(num5 & VSLayerMask.GroundAndAir) > 0 && reference.DeterminActiveEnemyUnits(isSpace: false, tick))
				{
					reference.ActiveEnemyUnits_Ground(factory, prefabDesc);
				}
				int entityId = reference.entityId;
				if (reference.type == ETurretType.Disturb)
				{
					entityAnimPool[entityId].state = 1u;
					if (reference.CalculateAnimState(num3) > 1)
					{
						float anim_working_length = prefabDesc.anim_working_length;
						entityAnimPool[entityId].working_length = anim_working_length;
						if (entityAnimPool[entityId].time < anim_working_length)
						{
							entityAnimPool[entityId].time += num;
						}
						if (entityAnimPool[entityId].time > anim_working_length)
						{
							entityAnimPool[entityId].time = anim_working_length - 0.01f;
						}
					}
					else
					{
						float anim_working_length2 = prefabDesc.anim_working_length;
						entityAnimPool[entityId].working_length = anim_working_length2;
						if (entityAnimPool[entityId].time > 0f)
						{
							entityAnimPool[entityId].time -= num;
						}
						if (entityAnimPool[entityId].time < 0f)
						{
							entityAnimPool[entityId].time = 0f;
						}
					}
					entityAnimPool[entityId].power = num3;
				}
				else
				{
					bool num6 = reference.isWorking && num3 >= 0.1f;
					float num7 = (float)(entityAnimPool[entityId].state / 100000) / 100f;
					int num8 = (int)((num7 - (float)(int)num7) * 100f + 0.5f);
					if (num6)
					{
						num8++;
						if (num8 > 40)
						{
							num8 = 40;
						}
					}
					else
					{
						num8--;
						if (num8 < 0)
						{
							num8 = 0;
						}
					}
					uint num9 = reference.CalculateAnimState(num3);
					entityAnimPool[entityId].prepare_length = reference.localDir.x;
					entityAnimPool[entityId].working_length = reference.localDir.y;
					entityAnimPool[entityId].power = reference.localDir.z;
					entityAnimPool[entityId].state = (uint)((int)num9 + (reference.supernovaBursting ? ((int)(10 + (uint)(reference.supernova_strength * 10f + 0.5f) * 100)) : (reference.supernovaCharging ? (-reference.supernovaTick * 100) : 0)) + num8 * 100000 + reference.muzzleIndex * 10000000);
					entityAnimPool[entityId].time = ((prefabDesc.turretMuzzleCount == 1) ? ((1f - (float)reference.roundFire / (float)prefabDesc.turretRoundInterval) * 10f) : ((1f - (float)reference.muzzleFire / (float)prefabDesc.turretMuzzleInterval) * 10f));
				}
				if ((entitySignPool[entityId].signType == 0 || entitySignPool[entityId].signType > 3) && reference.type != ETurretType.Laser)
				{
					entitySignPool[entityId].signType = ((reference.bulletCount <= 0 && reference.itemCount <= 0) ? 14u : 0u);
				}
			}
			DeepProfiler.EndSample(-1, -2L);
		}
		engagingTurretTotalCount = engagingGaussCount + engagingLaserCount + engagingCannonCount + engagingPlasmaCount + engagingMissileCount + engagingLocalPlasmaCount;
		if (num2 < incomingSupernovaTime)
		{
			incomingSupernovaTime = num2;
		}
	}

	public void PostGameTick(long tick)
	{
		bool flag = false;
		EnemyData[] enemyPool = spaceSector.enemyPool;
		for (int num = localGlobalTargetCursor - 1; num >= 0; num--)
		{
			TimedSkillTarget timedSkillTarget = globalTargets[num];
			if (timedSkillTarget.type == ETargetType.Enemy)
			{
				int astroId = timedSkillTarget.astroId;
				if ((astroId > 1000000 || astroId == 0) && (timedSkillTarget.id == 0 || enemyPool[timedSkillTarget.id].id != timedSkillTarget.id || enemyPool[timedSkillTarget.id].isInvincible))
				{
					RemoveGlobalTargets(num);
					flag = true;
				}
			}
		}
		if (flag)
		{
			ArrangeGlobalTargets();
		}
		if (turrets.count <= 0)
		{
			return;
		}
		DeepProfiler.BeginSample(DPEntry.Turret, -1, -1L);
		EntityData[] entityPool = factory.entityPool;
		AnimData[] entityAnimPool = factory.entityAnimPool;
		PowerSystem powerSystem = factory.powerSystem;
		float[] networkServes = powerSystem.networkServes;
		PowerConsumerComponent[] consumerPool = powerSystem.consumerPool;
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			ref TurretComponent reference = ref buffer[i];
			if (reference.id == i)
			{
				reference.PostGameTick(factory, PlanetFactory.PrefabDescByModelIndex[entityPool[reference.entityId].modelIndex], entityAnimPool, tick, networkServes[consumerPool[reference.pcId].networkId]);
			}
		}
		DeepProfiler.EndSample(-1, -2L);
	}

	public void UpdateMatchSpaceEnemies()
	{
		matchHiveLevel0.Clear();
		if (!turretEnableDefenseSpace)
		{
			return;
		}
		AstroData[] astros = spaceSector.astros;
		_ = spaceSector.enemyPool;
		_ = factory.planet.astroId;
		EnemyDFHiveSystem enemyDFHiveSystem = spaceSector.dfHives[planet.star.index];
		VectorLF3 uPosition = planet.uPosition;
		int id = planet.star.id;
		double num = 169000000.0;
		while (enemyDFHiveSystem != null)
		{
			if (!enemyDFHiveSystem.isEmpty && enemyDFHiveSystem.starData.id == id && (astros[enemyDFHiveSystem.hiveAstroId - 1000000].uPos - uPosition).sqrMagnitude < num)
			{
				matchHiveLevel0.Add(enemyDFHiveSystem.hiveAstroId);
			}
			enemyDFHiveSystem = enemyDFHiveSystem.nextSibling;
		}
	}

	public void UpdateOtherGlobalTargets()
	{
		otherGlobalTargetCursor = localGlobalTargetCursor;
		if (!turretEnableDefenseSpace)
		{
			return;
		}
		PlanetData orbitAroundPlanet = planet.orbitAroundPlanet;
		if (orbitAroundPlanet == null)
		{
			return;
		}
		double num = PlanetFactory.PrefabDescByModelIndex[407].turretSpaceAttackRange - 400f;
		double num2 = num * num;
		int planetCount = planet.star.planetCount;
		PlanetData[] planets = planet.star.planets;
		for (int i = 0; i < planetCount; i++)
		{
			if (planets[i].orbitAroundPlanet != orbitAroundPlanet || planets[i] == planet)
			{
				continue;
			}
			PlanetFactory planetFactory = planets[i].factory;
			if (planetFactory != null && !((planet.uPosition - planets[i].uPosition).sqrMagnitude > num2))
			{
				DefenseSystem defenseSystem = planetFactory.defenseSystem;
				TimedSkillTarget[] array = defenseSystem.globalTargets;
				int num3 = defenseSystem.localGlobalTargetCursor;
				for (int j = 0; j < num3; j++)
				{
					AddOtherGlobalTargets(ref array[j]);
				}
			}
		}
	}

	public void SetGroupTurretsSupernova(int group)
	{
		if (group == 0)
		{
			return;
		}
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			ref TurretComponent reference = ref buffer[i];
			if (reference.id == i && reference.group == group)
			{
				reference.SetSupernova();
			}
		}
	}

	public void CancelGroupTurretSupernova(int group)
	{
		if (group == 0)
		{
			return;
		}
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			ref TurretComponent reference = ref buffer[i];
			if (reference.id == i && reference.group == group)
			{
				reference.CancelSupernova();
			}
		}
	}

	public int CalculateGroupTurretsCanStartSupernovaCount(int group)
	{
		if (group == 0)
		{
			return 0;
		}
		int num = 0;
		PowerSystem powerSystem = factory.powerSystem;
		float[] networkServes = powerSystem.networkServes;
		PowerConsumerComponent[] consumerPool = powerSystem.consumerPool;
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			ref TurretComponent reference = ref buffer[i];
			if (reference.id == i && reference.group == group && reference.canStartSupernova && networkServes[consumerPool[reference.pcId].networkId] > 0.3f)
			{
				num++;
			}
		}
		return num;
	}

	public void SetGlobalTurretsSupernova()
	{
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			ref TurretComponent reference = ref buffer[i];
			if (reference.id == i)
			{
				reference.SetSupernova();
			}
		}
	}

	public void CancelGlobalTurretSupernova()
	{
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			ref TurretComponent reference = ref buffer[i];
			if (reference.id == i)
			{
				reference.CancelSupernova();
			}
		}
	}

	public int CalculateGlobalTurretsCanStartSupernovaCount()
	{
		int num = 0;
		PowerSystem powerSystem = factory.powerSystem;
		float[] networkServes = powerSystem.networkServes;
		PowerConsumerComponent[] consumerPool = powerSystem.consumerPool;
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			ref TurretComponent reference = ref buffer[i];
			if (reference.id == i && reference.canStartSupernova && networkServes[consumerPool[reference.pcId].networkId] > 0.3f)
			{
				num++;
			}
		}
		return num;
	}

	public void ConnectToTurret(int turretId, int targetBeltId)
	{
		if (turretId != 0 && turrets.buffer[turretId].id == turretId && targetBeltId != 0)
		{
			turrets.buffer[turretId].SetTargetBelt(targetBeltId);
		}
	}

	public void DisconnectToTurret(int turretId, int removingBeltId)
	{
		if (turretId != 0 && turrets.buffer[turretId].id == turretId && removingBeltId != 0 && turrets.buffer[turretId].targetBeltId == removingBeltId)
		{
			turrets.buffer[turretId].SetTargetBelt(0);
		}
	}

	public void TakeBackItems_Turret(Player player, int turretId)
	{
		if (turretId == 0)
		{
			return;
		}
		ref TurretComponent reference = ref turrets.buffer[turretId];
		if (reference.id == turretId && reference.type != ETurretType.Laser)
		{
			int itemId = reference.itemId;
			int itemCount = reference.itemCount;
			int itemInc = reference.itemInc;
			if (itemCount > 0)
			{
				int upCount = player.TryAddItemToPackage(itemId, itemCount, itemInc, throwTrash: true, reference.entityId);
				UIItemup.Up(itemId, upCount);
			}
			reference.ClearItem();
		}
	}

	public void ClearItems_Turret(int turretId)
	{
		if (turretId != 0)
		{
			ref TurretComponent reference = ref turrets.buffer[turretId];
			if (reference.id == turretId && reference.type != ETurretType.Laser)
			{
				reference.ClearItem();
			}
		}
	}

	public void SetGlobalTargetsCapacity(int newCapacity)
	{
		if (globalTargets == null)
		{
			globalTargets = new TimedSkillTarget[newCapacity];
		}
		else if (newCapacity > globalTargets.Length)
		{
			TimedSkillTarget[] array = globalTargets;
			globalTargets = new TimedSkillTarget[newCapacity];
			Array.Copy(array, globalTargets, array.Length);
		}
	}

	public void AddGlobalTargets(ref TimedSkillTarget target)
	{
		if (localGlobalTargetCursor == globalTargets.Length)
		{
			SetGlobalTargetsCapacity(localGlobalTargetCursor * 2);
		}
		globalTargets[localGlobalTargetCursor++] = target;
	}

	private void AddOtherGlobalTargets(ref TimedSkillTarget target)
	{
		if (otherGlobalTargetCursor == globalTargets.Length)
		{
			SetGlobalTargetsCapacity(otherGlobalTargetCursor * 2);
		}
		globalTargets[otherGlobalTargetCursor++] = target;
	}

	public void RemoveGlobalTargets(int index)
	{
		globalTargets[index].id = 0;
	}

	public void RemoveGlobalTargets(ETargetType type, int id)
	{
		bool flag = false;
		int astroId = planet.astroId;
		for (int num = localGlobalTargetCursor - 1; num >= 0; num--)
		{
			if (globalTargets[num].astroId == astroId && type == globalTargets[num].type && id == globalTargets[num].id)
			{
				RemoveGlobalTargets(num);
				flag = true;
			}
		}
		if (flag)
		{
			ArrangeGlobalTargets();
		}
	}

	public void ArrangeGlobalTargets()
	{
		int num = 0;
		for (int i = 0; i < localGlobalTargetCursor; i++)
		{
			if (globalTargets[i].id > 0)
			{
				if (i == num)
				{
					num++;
					continue;
				}
				globalTargets[num++] = globalTargets[i];
				globalTargets[i].id = 0;
			}
		}
		localGlobalTargetCursor = num;
	}

	private void UpdateSpaceUniqueGlobalTargets()
	{
		if (globalTargets == null)
		{
			return;
		}
		spaceUniqueGlobalTargets.Clear();
		int astroId = planet.astroId;
		for (int i = 0; i < localGlobalTargetCursor; i++)
		{
			if (globalTargets[i].astroId != astroId && !spaceUniqueGlobalTargets.Contains(globalTargets[i].id))
			{
				spaceUniqueGlobalTargets.Add(globalTargets[i].id);
			}
		}
	}

	public void RefreshTurretSearchPair()
	{
		if (turrets.count == 0)
		{
			return;
		}
		ClearTurretPairs();
		int cursor = turrets.cursor;
		TurretComponent[] buffer = turrets.buffer;
		for (int i = 1; i < cursor; i++)
		{
			if (buffer[i].id == i)
			{
				MatchTurretPair(ref buffer[i]);
			}
		}
	}

	public void SetTurretPairsCapacity(int newCapacity)
	{
		if (turretSearchPairs == null)
		{
			turretSearchPairs = new TurretSearchPair[newCapacity];
		}
		else if (newCapacity > turretSearchPairs.Length)
		{
			TurretSearchPair[] array = turretSearchPairs;
			turretSearchPairs = new TurretSearchPair[newCapacity];
			Array.Copy(array, turretSearchPairs, array.Length);
		}
	}

	public void AddTurretPair(ref TurretComponent turret, ESearchType sType, int sId, float value = 0f)
	{
		if (turretSearchPairs == null)
		{
			SetTurretPairsCapacity(8);
		}
		if (turretSearchPairCount == turretSearchPairs.Length)
		{
			SetTurretPairsCapacity(turretSearchPairs.Length * 2);
		}
		turretSearchPairs[turretSearchPairCount++] = new TurretSearchPair(turret.id, sType, sId, value);
		turret.searchPairCount++;
	}

	public void ClearTurretPairs()
	{
		turretSearchPairCount = 0;
		if (turretSearchPairs != null)
		{
			Array.Clear(turretSearchPairs, 0, turretSearchPairs.Length);
		}
	}

	private void MatchTurretPair(ref TurretComponent turret)
	{
		turret.searchPairBeginIndex = turretSearchPairCount;
		turret.searchPairCount = 0;
		if ((turret.vsCaps & VSLayerMask.GroundAndAir) == 0)
		{
			return;
		}
		EntityData[] entityPool = factory.entityPool;
		EnemyData[] enemyPool = factory.enemyPool;
		ref EntityData reference = ref entityPool[turret.entityId];
		Vector3 pos = reference.pos;
		Quaternion q = reference.rot;
		Vector3 result = default(Vector3);
		PrefabDesc obj = PlanetFactory.PrefabDescByModelIndex[reference.modelIndex];
		float turretMinAttackRange = obj.turretMinAttackRange;
		float num = obj.turretMaxAttackRange + 40f;
		float num2 = turretMinAttackRange * turretMinAttackRange;
		float num3 = num * num;
		float realRadius = factory.planet.realRadius;
		DFGBaseComponent[] buffer = factory.enemySystem.bases.buffer;
		int cursor = factory.enemySystem.bases.cursor;
		for (int i = 1; i < cursor; i++)
		{
			if (buffer[i] == null || buffer[i].id != i)
			{
				continue;
			}
			int enemyId = buffer[i].enemyId;
			ref EnemyData reference2 = ref enemyPool[enemyId];
			if (reference2.id != enemyId)
			{
				continue;
			}
			Vector3 v = (Vector3)reference2.pos - pos;
			Maths.QInvRotate_ref(ref q, ref v, ref result);
			if (result.y < 0f - realRadius)
			{
				continue;
			}
			float num4 = result.x * result.x + result.z * result.z;
			if (num4 > num3 || num4 < num2)
			{
				continue;
			}
			bool flag = false;
			for (int j = turret.searchPairBeginIndex; j < turret.searchPairCount; j++)
			{
				if (turretSearchPairs[j].searchType == ESearchType.EnemyBase && turretSearchPairs[j].searchId == reference2.id)
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				AddTurretPair(ref turret, ESearchType.EnemyBase, i);
			}
		}
		Vector3 vector = pos;
		float num5 = num;
		float cellSize = HashSystem.cellSize;
		int num6 = 32;
		int num7 = 5;
		HashSystem.Cell[] bucketMap = HashSystem.bucketMap;
		int num8 = (int)((vector.x + 270f) / cellSize);
		int num9 = (int)((vector.y + 270f) / cellSize);
		int num10 = (int)((vector.z + 270f) / cellSize);
		num8 = ((num8 >= 99) ? 99 : ((num8 >= 0) ? num8 : 0));
		num9 = ((num9 >= 99) ? 99 : ((num9 >= 0) ? num9 : 0));
		num10 = ((num10 >= 99) ? 99 : ((num10 >= 0) ? num10 : 0));
		int num11 = num10 * 10000 + num9 * 100 + num8 << num7;
		for (int k = 0; k < num6; k++)
		{
			HashSystem.Cell cell = bucketMap[num11 + k];
			if ((float)cell.dist <= num5)
			{
				AddTurretPair(ref turret, ESearchType.HashBlock, cell.bucketIndex);
				continue;
			}
			break;
		}
	}

	public void UnderAttack(int id, int astroId, ETargetType type)
	{
		TimedSkillTarget target = new TimedSkillTarget
		{
			id = id,
			astroId = astroId,
			type = type,
			lifeTick = 600
		};
		if (globalTargets == null)
		{
			return;
		}
		bool flag = false;
		for (int i = 0; i < localGlobalTargetCursor; i++)
		{
			if (globalTargets[i].id == target.id && globalTargets[i].astroId == target.astroId && globalTargets[i].type == target.type)
			{
				flag = true;
				globalTargets[i] = target;
				break;
			}
		}
		if (!flag)
		{
			AddGlobalTargets(ref target);
		}
	}
}
