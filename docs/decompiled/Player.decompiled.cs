using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class Player
{
	public delegate void DItemNotify(int itemId, int count, int inc);

	public delegate void DItemSimpleNotify(int itemId, int count);

	public int packageColCount;

	public bool isAlive;

	public int deathCount;

	public int timeSinceKilled;

	public int invincibleTicks;

	public VectorLF3 uPosition;

	public Quaternion uRotation;

	public EMovementState movementState;

	public float warpState;

	public bool warpCommand;

	public VectorLF3 uVelocity;

	private bool _combatState;

	private int _planetId;

	public int protoId { get; private set; }

	public GameObject gameObject { get; private set; }

	public Transform transform { get; private set; }

	public Transform cameraTarget { get; private set; }

	public Transform buildTarget { get; private set; }

	public PlanetData planetData { get; private set; }

	public PlayerController controller { get; private set; }

	public PlayerControlGizmo gizmo { get; private set; }

	public PlayerAnimator animator { get; private set; }

	public PlayerAudio audio { get; private set; }

	public PlayerEffect effect { get; private set; }

	public MechaArmorModel mechaArmorModel { get; private set; }

	public StorageComponent package { get; private set; }

	public DeliveryPackage deliveryPackage { get; private set; }

	public PlayerPackageUtility packageUtility { get; private set; }

	public PlayerNavigation navigation { get; private set; }

	public PlayerBodyPart bodyPart { get; private set; }

	public bool sailing => movementState >= EMovementState.Sail;

	public bool warping
	{
		get
		{
			if (!(warpState > 0f))
			{
				return warpCommand;
			}
			return true;
		}
	}

	public bool navigating => navigation.navigating;

	public bool respawning => controller.actionDeath.respawning;

	public bool invincible => invincibleTicks > 0;

	public bool fastTravelling => controller.actionSail.fastTravelling;

	public int inhandItemId { get; private set; }

	public int inhandItemCount { get; private set; }

	public int inhandItemInc { get; private set; }

	public long sandCount { get; private set; }

	public bool combatState
	{
		get
		{
			return _combatState;
		}
		set
		{
			if (value != _combatState)
			{
				_combatState = value;
				if (_combatState)
				{
					this.onEnterCombatState?.Invoke();
				}
				else
				{
					this.onExitCombatState?.Invoke();
				}
			}
		}
	}

	public PlayerOrder orders { get; private set; }

	public Mecha mecha { get; private set; }

	public OrderNode currentOrder => orders.currentOrder;

	public int planetId
	{
		get
		{
			return _planetId;
		}
		set
		{
			if (GameMain.galaxy == null)
			{
				_planetId = 0;
				planetData = null;
				transform.SetParent(null, worldPositionStays: true);
				transform.transform.localScale = Vector3.one;
				return;
			}
			_ = planetData;
			planetData = GameMain.galaxy.PlanetById(value);
			if (planetData != null)
			{
				_planetId = planetData.id;
				if (planetData.gameObject != null)
				{
					transform.SetParent(planetData.gameObject.transform, worldPositionStays: true);
					transform.localPosition = Maths.QInvRotateLF(planetData.runtimeRotation, uPosition - planetData.uPosition);
					transform.transform.localScale = Vector3.one;
				}
				else
				{
					transform.SetParent(null, worldPositionStays: true);
					transform.transform.localScale = Vector3.one;
				}
			}
			else
			{
				_planetId = 0;
				transform.SetParent(null, worldPositionStays: true);
				transform.localPosition = Vector3.zero;
				transform.transform.localScale = Vector3.one;
			}
		}
	}

	public Transform planetTrans
	{
		get
		{
			if (planetData != null && planetData.gameObject != null)
			{
				return planetData.gameObject.transform;
			}
			return null;
		}
	}

	public PlanetFactory factory
	{
		get
		{
			if (planetData != null && planetData.factoryLoaded)
			{
				return planetData.factory;
			}
			return null;
		}
	}

	public FactoryModel factoryModel
	{
		get
		{
			if (planetData != null && planetData.factoryLoaded)
			{
				return planetData.factoryModel;
			}
			return null;
		}
	}

	public FactoryAudio factoryAudio
	{
		get
		{
			if (planetData != null && planetData.factoryLoaded)
			{
				return planetData.factoryAudio;
			}
			return null;
		}
	}

	public PlanetFactory nearestFactory
	{
		get
		{
			if (factory != null)
			{
				return factory;
			}
			double num = double.MaxValue;
			PlanetFactory planetFactory = null;
			StarData localStar = GameMain.localStar;
			if (localStar != null)
			{
				PlanetData[] planets = localStar.planets;
				int num2 = planets.Length;
				for (int i = 0; i < num2; i++)
				{
					PlanetData planetData = planets[i];
					if (planetData.factory != null)
					{
						double magnitude = (planetData.uPosition - uPosition).magnitude;
						magnitude -= (double)planetData.realRadius;
						if (magnitude < num)
						{
							num = magnitude;
							planetFactory = planetData.factory;
						}
					}
				}
			}
			if (planetFactory != null)
			{
				return planetFactory;
			}
			PlanetFactory[] factories = controller.gameData.factories;
			int num3 = factories.Length;
			for (int j = 0; j < num3; j++)
			{
				PlanetFactory planetFactory2 = factories[j];
				if (planetFactory2 == null)
				{
					break;
				}
				PlanetData planet = planetFactory2.planet;
				double magnitude2 = (planet.uPosition - uPosition).magnitude;
				magnitude2 -= (double)planet.realRadius;
				if (magnitude2 < num)
				{
					num = magnitude2;
					planetFactory = planetFactory2;
				}
			}
			return planetFactory;
		}
	}

	public Vector3 position
	{
		get
		{
			return transform.localPosition;
		}
		set
		{
			transform.localPosition = value;
		}
	}

	public Vector3 forward => controller.model.forward;

	public float speed => controller.speed;

	public event Action<long, long, ESandSource> sandCountChanged;

	public event Action onEnterCombatState;

	public event Action onExitCombatState;

	public event Action<int, int, int> onIntendToTransferItems;

	public event Action<int> onCollectSandFromTrash;

	public event Action onLocalAstroChange;

	public event Action onPlayerKilled;

	public event DItemNotify onPackageAddItem;

	public event DItemNotify onDeliveryPackageAddItem;

	public event DItemSimpleNotify onReplenishPreferred;

	public int GetPackageColumnCount()
	{
		if (packageColCount < 10)
		{
			return 10;
		}
		if (packageColCount > 30)
		{
			return 30;
		}
		return packageColCount;
	}

	public void SetSandCount(long newSandCount, ESandSource sandSource)
	{
		if (newSandCount <= 0)
		{
			newSandCount = 0L;
		}
		long num = newSandCount - sandCount;
		sandCount = newSandCount;
		if (num != 0L && this.sandCountChanged != null)
		{
			this.sandCountChanged(sandCount, num, sandSource);
		}
	}

	public void IntendToTransferItems()
	{
		if (this.onIntendToTransferItems != null && inhandItemId != 0 && inhandItemCount != 0)
		{
			this.onIntendToTransferItems(inhandItemId, inhandItemCount, inhandItemInc);
		}
	}

	public void NotifyLocalAstroChange()
	{
		if (this.onLocalAstroChange != null)
		{
			this.onLocalAstroChange();
		}
	}

	public void NotifySandCollectFromTrash(int sandCount)
	{
		if (this.onCollectSandFromTrash != null)
		{
			this.onCollectSandFromTrash(sandCount);
		}
	}

	public void Order(OrderNode order, bool multiple)
	{
		if (multiple)
		{
			orders.Enqueue(order);
		}
		else
		{
			orders.Order(order);
		}
	}

	public void AchieveOrder()
	{
		orders.Achieve();
	}

	public void AbortOrder()
	{
		orders.Abort();
	}

	public void ClearOrders()
	{
		orders.Clear();
	}

	public void SetHandItemId_Unsafe(int id)
	{
		if (id < 0)
		{
			id = 0;
		}
		inhandItemId = id;
	}

	public void SetHandItemCount_Unsafe(int cnt)
	{
		if (cnt < 0)
		{
			cnt = 0;
		}
		inhandItemCount = cnt;
	}

	public void SetHandItemInc_Unsafe(int inc)
	{
		if (inc < 0)
		{
			inc = 0;
		}
		inhandItemInc = inc;
	}

	public void AddHandItemCount_Unsafe(int addcnt)
	{
		inhandItemCount += addcnt;
		if (inhandItemCount < 0)
		{
			inhandItemCount = 0;
		}
	}

	public void AddHandItemInc_Unsafe(int addinc)
	{
		inhandItemInc += addinc;
		if (inhandItemInc < 0)
		{
			inhandItemInc = 0;
		}
	}

	public void SetHandItems(int id, int cnt, int ref_grid = 0)
	{
		if (id < 0)
		{
			id = 0;
		}
		if (cnt < 0)
		{
			cnt = 0;
		}
		if (id == inhandItemId && cnt == inhandItemCount)
		{
			return;
		}
		if (id == 0 && inhandItemId == 0)
		{
			inhandItemId = 0;
			inhandItemCount = 0;
			return;
		}
		if (inhandItemId > 0 && inhandItemCount > 0)
		{
			PutHandItems();
		}
		inhandItemId = 0;
		inhandItemCount = 0;
		if (id > 0)
		{
			if (cnt == 0)
			{
				inhandItemId = id;
				inhandItemCount = 0;
				inhandItemInc = 0;
			}
			else
			{
				package.TakeItemFromGrid(ref_grid, ref id, ref cnt, out var inc);
				inhandItemId = id;
				inhandItemCount = cnt;
				inhandItemInc = inc;
			}
		}
	}

	public int UseHandItems(int useCnt, out int useInc)
	{
		useInc = 0;
		if (inhandItemId > 0)
		{
			if (inhandItemCount > useCnt)
			{
				int n = inhandItemCount;
				int m = inhandItemInc;
				useInc = split_inc(ref n, ref m, useCnt);
				inhandItemInc = m;
				inhandItemCount = n;
				return useCnt;
			}
			useInc = inhandItemInc;
			inhandItemCount = 0;
			inhandItemInc = 0;
			return inhandItemCount;
		}
		return 0;
	}

	private void PutHandItems()
	{
		TryAddItemToPackage(inhandItemId, inhandItemCount, inhandItemInc, throwTrash: true);
		inhandItemId = 0;
		inhandItemCount = 0;
		inhandItemInc = 0;
	}

	public void SendItemToPlayer(ref int itemId, ref int itemCount, ref int itemInc, bool toPackage, ItemBundle sentList)
	{
		if (itemId <= 0 || itemCount <= 0)
		{
			return;
		}
		if (toPackage)
		{
			int remainInc;
			int num = package.AddItemStacked(itemId, itemCount, itemInc, out remainInc);
			NotifyPackageAddItem(itemId, num, itemInc - remainInc);
			itemCount -= num;
			itemInc = remainInc;
			sentList?.Alter(itemId, num);
			if (itemCount <= 0)
			{
				itemId = 0;
				itemCount = 0;
				itemInc = 0;
			}
		}
		else if (inhandItemId == 0 || inhandItemId == itemId)
		{
			inhandItemId = itemId;
			inhandItemCount += itemCount;
			inhandItemInc += itemInc;
			sentList?.Alter(itemId, itemCount);
			itemId = 0;
			itemCount = 0;
			itemInc = 0;
		}
	}

	public void TakeItemFromPlayer(ref int itemId, ref int itemCount, out int itemInc, bool fromPackage, ItemBundle takeList)
	{
		itemInc = 0;
		if (itemId == 0 || itemCount == 0)
		{
			itemId = 0;
			itemCount = 0;
		}
		else if (fromPackage)
		{
			package.TakeTailItems(ref itemId, ref itemCount, out itemInc);
			if (itemId > 0 && itemCount > 0)
			{
				takeList?.Alter(itemId, itemCount);
				return;
			}
			itemId = 0;
			itemCount = 0;
			itemInc = 0;
		}
		else if (inhandItemId == itemId && inhandItemCount > 0)
		{
			int n = inhandItemCount;
			int m = inhandItemInc;
			int num = ((inhandItemCount < itemCount) ? inhandItemCount : itemCount);
			int num2 = split_inc(ref n, ref m, num);
			itemId = inhandItemId;
			itemCount = num;
			itemInc = num2;
			inhandItemCount -= num;
			inhandItemInc -= num2;
			if (inhandItemCount <= 0)
			{
				inhandItemId = 0;
				inhandItemCount = 0;
				inhandItemInc = 0;
			}
			takeList?.Alter(itemId, itemCount);
		}
		else
		{
			itemId = 0;
			itemCount = 0;
			itemInc = 0;
		}
	}

	private int split_inc(ref int n, ref int m, int p)
	{
		if (n == 0)
		{
			return 0;
		}
		int num = m / n;
		int num2 = m - num * n;
		n -= p;
		num2 -= n;
		num = ((num2 > 0) ? (num * p + num2) : (num * p));
		m -= num;
		return num;
	}

	public int TryAddItemToPackage(int itemId, int count, int inc, bool throwTrash, int objId = 0, bool trashLife = false)
	{
		if (itemId == 1099 && count > 0)
		{
			SetSandCount(sandCount + count, ESandSource.Other);
			if (trashLife)
			{
				NotifySandCollectFromTrash(count);
			}
			return 0;
		}
		if (itemId > 0 && count > 0)
		{
			int remainInc;
			int num = package.AddItemStacked(itemId, count, inc, out remainInc);
			NotifyPackageAddItem(itemId, num, inc - remainInc);
			int num2 = count - num;
			if (num2 > 0 && deliveryPackage.unlocked)
			{
				int remainInc2;
				int num3 = deliveryPackage.AddItem(itemId, num2, remainInc, out remainInc2);
				NotifyDeliveryPackageAddItem(itemId, num3, remainInc - remainInc2);
				num2 -= num3;
				remainInc = remainInc2;
			}
			if (num2 > 0)
			{
				if (throwTrash)
				{
					ThrowTrash(itemId, num2, remainInc, objId, trashLife ? 1800 : 0);
				}
				else
				{
					ThrowHandItems();
					inhandItemId = itemId;
					inhandItemCount = num2;
					inhandItemInc = remainInc;
				}
			}
			if (trashLife && num > 0 && itemId > 0)
			{
				mecha.AddProductionStat(itemId, num, nearestFactory);
			}
			return num;
		}
		return 0;
	}

	public void ThrowTrash(int itemId, int count, int inc, int objId, int life = 0)
	{
		VFAudio.Create("knock-0", null, position, play: true, 3, -1, -1L);
		controller.gameData.trashSystem.AddTrash(itemId, count, inc, objId, life);
	}

	public void ThrowHandItems()
	{
		if (inhandItemId > 0 && inhandItemCount > 0)
		{
			VFAudio.Create("knock-0", null, position, play: true, 3, -1, -1L);
			controller.gameData.trashSystem.AddTrash(inhandItemId, inhandItemCount, inhandItemInc, 0);
		}
		inhandItemId = 0;
		inhandItemCount = 0;
		inhandItemInc = 0;
	}

	public void NotifyPackageAddItem(int itemId, int count, int inc)
	{
		if (count > 0 && itemId > 0)
		{
			if (itemId == 1099)
			{
				ExchangeSand();
			}
			try
			{
				this.onPackageAddItem?.Invoke(itemId, count, inc);
			}
			catch (Exception message)
			{
				Debug.LogError(message);
			}
		}
	}

	public void NotifyReplenishPreferred(int itemId, int count)
	{
		if (count > 0 && itemId > 0 && itemId != 1099)
		{
			try
			{
				this.onReplenishPreferred?.Invoke(itemId, count);
			}
			catch (Exception message)
			{
				Debug.LogError(message);
			}
		}
	}

	public void NotifyDeliveryPackageAddItem(int itemId, int count, int inc)
	{
		if (count > 0 && itemId > 0)
		{
			try
			{
				this.onDeliveryPackageAddItem?.Invoke(itemId, count, inc);
			}
			catch (Exception message)
			{
				Debug.LogError(message);
			}
		}
	}

	public void ExchangeSand()
	{
		int num = 0;
		for (int i = 0; i < package.size; i++)
		{
			if (package.grids[i].itemId == 1099)
			{
				num += package.grids[i].count;
				package.grids[i].itemId = 0;
				package.grids[i].filter = 0;
				package.grids[i].count = 0;
				package.grids[i].inc = 0;
				package.grids[i].stackSize = 0;
			}
		}
		SetSandCount(sandCount + num, ESandSource.Other);
	}

	public static Player Create(GameData gameData, int protoId)
	{
		PlayerProto playerProto = LDB.players.Select(protoId);
		if (playerProto != null)
		{
			GameObject gameObject = Resources.Load<GameObject>(playerProto.PrefabPath);
			GameObject gameObject2 = UnityEngine.Object.Instantiate(gameObject);
			gameObject2.name = gameObject.name;
			Player player = new Player();
			player.protoId = protoId;
			player.packageColCount = 10;
			player.isAlive = true;
			player.deathCount = 0;
			player.invincibleTicks = 0;
			player.gameObject = gameObject2;
			player.transform = gameObject2.transform;
			GameObject gameObject3 = new GameObject("Camera Target");
			gameObject3.transform.SetParent(player.transform, worldPositionStays: false);
			player.cameraTarget = gameObject3.transform;
			GameObject gameObject4 = new GameObject("Build Target");
			gameObject4.transform.SetParent(null, worldPositionStays: false);
			player.uRotation = Quaternion.identity;
			player.mecha = new Mecha();
			player.mecha.Init(gameData, player);
			player.deliveryPackage = new DeliveryPackage();
			player.deliveryPackage.Init();
			player.buildTarget = gameObject4.transform;
			player.controller = gameObject2.GetComponent<PlayerController>();
			player.animator = gameObject2.GetComponent<PlayerAnimator>();
			player.animator.player = player;
			player.audio = gameObject2.GetComponent<PlayerAudio>();
			player.audio.player = player;
			player.effect = gameObject2.GetComponent<PlayerEffect>();
			player.effect.player = player;
			player.mechaArmorModel = gameObject2.GetComponentInChildren<MechaArmorModel>();
			player.mechaArmorModel._Create();
			player.orders = new PlayerOrder(player);
			player.controller.gameData = gameData;
			player.controller.player = player;
			player.controller.mecha = player.mecha;
			player.gizmo = new PlayerControlGizmo(player);
			player.navigation = new PlayerNavigation(gameData, player);
			player.navigation.Init();
			player.sandCount = 0L;
			player.bodyPart = gameObject2.GetComponent<PlayerBodyPart>();
			player.bodyPart.player = player;
			player.controller.Init();
			player.animator.Init();
			return player;
		}
		return null;
	}

	public void SetForNewGame()
	{
		packageColCount = 10;
		package = new StorageComponent(Configs.freeMode.playerPackageSize);
		package.type = EStorageType.Default;
		package.isPlayerInventory = true;
		IDCNTINC[] items = Configs.freeMode.items;
		if (items != null)
		{
			for (int i = 0; i < items.Length; i++)
			{
				TryAddItemToPackage(items[i].id, items[i].count, 0, throwTrash: false);
			}
		}
		package.onStorageSizeChange += OnPackageSizeChange;
		deliveryPackage.SetForNewGame();
		deliveryPackage.rowCount = (package.size - 1) / GetPackageColumnCount() + 1;
		packageUtility = new PlayerPackageUtility(this);
		mecha.SetForNewGame();
		navigation.SetForNewGame();
	}

	public void SetAfterGameDataReady()
	{
		controller.SetWhenGameDataReady();
		deliveryPackage.NotifySizeChange();
		mechaArmorModel._Init(this);
		if (isAlive)
		{
			mechaArmorModel._Open();
			return;
		}
		mechaArmorModel.SetDead();
		GameMain.UnlockPlayerKilledPauseOneFrame();
	}

	public void SetReady()
	{
		controller.SetReady();
	}

	public void Kill()
	{
		if (isAlive)
		{
			isAlive = false;
			deathCount++;
			timeSinceKilled = 0;
			invincibleTicks = 0;
			warpCommand = false;
			combatState = false;
			mecha.Kill();
			mechaArmorModel.Kill();
			controller.Kill();
			if (planetData != null)
			{
				movementState = EMovementState.Walk;
			}
			NotifyPlayerKilled();
			VFAudio.Create("mecha-death", transform, Vector3.zero, play: true, 0, -1, -1L);
		}
	}

	public void NotifyPlayerKilled()
	{
		if (this.onPlayerKilled != null)
		{
			this.onPlayerKilled();
		}
		GameMain.gameScenario.NotifyOnPlayerKilled();
	}

	public void PrepareRedeploy()
	{
		mecha.PrepareRedeploy();
		packageUtility.ThrowAllItemsInAllPackage();
	}

	public void Free()
	{
		if (packageUtility != null)
		{
			packageUtility.Free();
			packageUtility = null;
		}
		if (package != null)
		{
			package.onStorageSizeChange -= OnPackageSizeChange;
			package.Free();
			package = null;
		}
		if (deliveryPackage != null)
		{
			deliveryPackage.Free();
			deliveryPackage = null;
		}
		if (controller != null)
		{
			controller.Free();
		}
		else
		{
			Debug.Log("! Player Controller 提前销毁 !");
			controller.Free();
		}
		if (gameObject != null)
		{
			UnityEngine.Object.Destroy(gameObject);
			gameObject = null;
		}
		if (navigation != null)
		{
			navigation.Free();
			navigation = null;
		}
		if (mechaArmorModel != null)
		{
			mechaArmorModel._Destroy();
			mechaArmorModel = null;
		}
		if (mecha != null)
		{
			mecha.Free();
			mecha = null;
		}
		if (buildTarget != null)
		{
			UnityEngine.Object.Destroy(buildTarget.gameObject);
			buildTarget = null;
		}
		sandCount = 0L;
	}

	public void GameTick(long time)
	{
		float dt = 1f / 60f;
		mecha.GenerateEnergy(1.0 / 60.0);
		DeepProfiler.BeginSample(DPEntry.Icarus, -1, 102L);
		controller.GameTick(time);
		DeepProfiler.EndSample(-1, -2L);
		DeepProfiler.BeginSample(DPEntry.Gizmos, -1, -1L);
		gizmo.GameTick();
		DeepProfiler.EndSample(-1, -2L);
		DeepProfiler.BeginSample(DPEntry.Icarus, -1, 112L);
		orders.GameTick(time);
		DeepProfiler.EndSample(-1, -2L);
		DeepProfiler.BeginSample(DPEntry.Icarus, -1, 101L);
		mecha.GameTick(time, dt);
		DeepProfiler.EndSample(-1, -2L);
		DeepProfiler.BeginSample(DPEntry.Icarus, -1, 50L);
		controller.actionCombat.AfterMechaGameTick(time);
		DeepProfiler.EndSample(-1, -2L);
		DeepProfiler.BeginSample(DPEntry.Gizmos, -1, -1L);
		gizmo.AfterMechaGameTick();
		DeepProfiler.EndSample(-1, -2L);
		ExchangeSand();
	}

	public void ApplyGamePauseState(bool isPaused)
	{
		controller.ApplyGamePauseState(isPaused);
	}

	public void OnDraw()
	{
		mecha.OnDraw();
	}

	public void OnPackageSizeChange()
	{
		deliveryPackage.rowCount = (package.size - 1) / GetPackageColumnCount() + 1;
		deliveryPackage.NotifySizeChange();
	}

	public void SetDeliveryItem(int deliveryIndex, int itemId)
	{
		deliveryPackage.SetDeliveryItem(deliveryIndex, itemId);
		if (factory != null && factory.transport.playerDeliveryEnabled)
		{
			factory.transport.RefreshDispenserTraffic(-(deliveryIndex + 1));
		}
		if (itemId == 0)
		{
			deliveryPackage.grids[deliveryIndex].ordered = 0;
		}
	}

	public void Export(BinaryWriter w)
	{
		w.Write(6);
		w.Write(planetId);
		w.Write(GetPackageColumnCount());
		w.Write(isAlive);
		w.Write(deathCount);
		w.Write(invincibleTicks);
		w.Write(position.x);
		w.Write(position.y);
		w.Write(position.z);
		w.Write(uPosition.x);
		w.Write(uPosition.y);
		w.Write(uPosition.z);
		w.Write(uRotation.x);
		w.Write(uRotation.y);
		w.Write(uRotation.z);
		w.Write(uRotation.w);
		w.Write((int)movementState);
		w.Write(warpState);
		w.Write(warpCommand);
		w.Write(uVelocity.x);
		w.Write(uVelocity.y);
		w.Write(uVelocity.z);
		w.Write(inhandItemId);
		w.Write(inhandItemCount);
		w.Write(inhandItemInc);
		mecha.Export(w);
		package.Export(w);
		deliveryPackage.Export(w);
		navigation.Export(w);
		w.Write(sandCount);
	}

	public void Import(BinaryReader r)
	{
		int num = r.ReadInt32();
		r.ReadInt32();
		if (num >= 6)
		{
			packageColCount = r.ReadInt32();
		}
		else
		{
			packageColCount = 10;
		}
		if (num >= 4)
		{
			isAlive = r.ReadBoolean();
			deathCount = r.ReadInt32();
			if (num >= 5)
			{
				invincibleTicks = r.ReadInt32();
			}
			else
			{
				invincibleTicks = 0;
			}
		}
		else
		{
			isAlive = true;
			deathCount = 0;
			invincibleTicks = 0;
		}
		Vector3 vector = default(Vector3);
		vector.x = r.ReadSingle();
		vector.y = r.ReadSingle();
		vector.z = r.ReadSingle();
		position = vector;
		uPosition.x = r.ReadDouble();
		uPosition.y = r.ReadDouble();
		uPosition.z = r.ReadDouble();
		uRotation.x = r.ReadSingle();
		uRotation.y = r.ReadSingle();
		uRotation.z = r.ReadSingle();
		uRotation.w = r.ReadSingle();
		movementState = (EMovementState)r.ReadInt32();
		warpState = r.ReadSingle();
		warpCommand = r.ReadBoolean();
		uVelocity.x = r.ReadDouble();
		uVelocity.y = r.ReadDouble();
		uVelocity.z = r.ReadDouble();
		inhandItemId = r.ReadInt32();
		inhandItemCount = r.ReadInt32();
		if (num >= 2)
		{
			inhandItemInc = r.ReadInt32();
		}
		else
		{
			inhandItemInc = 0;
		}
		_combatState = false;
		mecha.Import(r);
		package = new StorageComponent(10);
		package.type = EStorageType.Default;
		package.isPlayerInventory = true;
		package.Import(r);
		package.onStorageSizeChange += OnPackageSizeChange;
		if (num >= 3)
		{
			deliveryPackage.Import(r);
		}
		else
		{
			deliveryPackage.SetForNewGame();
		}
		deliveryPackage.rowCount = (package.size - 1) / GetPackageColumnCount() + 1;
		if (deliveryPackage.rowCount > 20)
		{
			deliveryPackage.rowCount = 20;
		}
		deliveryPackage.RecalcIndexMaps();
		packageUtility = new PlayerPackageUtility(this);
		if (num >= 1)
		{
			navigation.Import(r);
		}
		if (num >= 4)
		{
			sandCount = r.ReadInt64();
		}
		else
		{
			sandCount = r.ReadInt32();
		}
		if (GameMain.data.patch < 7)
		{
			Dictionary<int, TechState> techStates = GameMain.data.history.techStates;
			if (techStates[2303].unlocked)
			{
				deliveryPackage.stackSizeMultiplier += 2;
			}
			if (techStates[2304].unlocked)
			{
				deliveryPackage.colCount++;
				deliveryPackage.stackSizeMultiplier += 2;
				if (deliveryPackage.colCount > 5)
				{
					deliveryPackage.colCount = 5;
				}
			}
			if (techStates[2305].unlocked)
			{
				deliveryPackage.stackSizeMultiplier += 2;
			}
			if (techStates[2306].unlocked)
			{
				deliveryPackage.stackSizeMultiplier += 2;
			}
		}
		if (!isAlive)
		{
			timeSinceKilled = 65536;
			mechaArmorModel.wreckagesCenterUPos = uPosition;
		}
	}
}
