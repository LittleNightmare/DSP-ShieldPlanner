using System;
using UnityEngine;

public class PlayerController : MonoBehaviour
{
	public GameData gameData;

	public Player player;

	public Mecha mecha;

	[SerializeField]
	public Rigidbody rigid;

	public Transform model;

	public Transform posTracker;

	public Transform velTracker;

	[NonSerialized]
	public CommandState cmd;

	[NonSerialized]
	public Camera mainCamera;

	[NonSerialized]
	public Vector4 input0;

	[NonSerialized]
	public Vector4 input1;

	public Ray aimRay;

	public Ray fwdRay;

	public VectorLF3 aimRayUOrigin;

	public VectorLF3 aimRayUDir;

	public VectorLF3 fwdRayUOrigin;

	public VectorLF3 fwdRayUDir;

	private bool rigidbodySleep;

	public float overridePlayerSpeed;

	public PlayerAction_Navigate actionNavi;

	public PlayerAction_Rts actionRts;

	public PlayerMove_Walk actionWalk;

	public PlayerMove_Drift actionDrift;

	public PlayerMove_Fly actionFly;

	public PlayerMove_Sail actionSail;

	public PlayerAction_Combat actionCombat;

	public PlayerAction_Pick actionPick;

	public PlayerAction_Mine actionMine;

	public PlayerAction_Build actionBuild;

	public PlayerAction_Inspect actionInspect;

	public PlayerAction_Plant actionPlant;

	public PlayerAction_Death actionDeath;

	public PlayerAction[] actions;

	[NonSerialized]
	public EMovementState movementStateInFrame;

	[NonSerialized]
	public Vector3 velocityOnLanding;

	public float turning_raw;

	public float rolling;

	private float rollmax;

	public VectorLF3 universalGravity;

	public Vector3 localGravity;

	public float softLandingTime;

	public static bool operationWhenBuild;

	public static bool buildTargetAutoMove = true;

	public int curTravelStar;

	private VectorLF3 _lVelocity;

	private VectorLF3 _lForce;

	private Quaternion uRotationWanted;

	private Vector3 _vel_before_pause;

	private bool _pauseState;

	private VectorLF3 desireUPos = VectorLF3.zero;

	public bool cameraTargetLock;

	public bool cameraTargetLockExternal;

	public Vector3 memCameraTargetPos;

	public Quaternion memCameraTargetRot;

	private bool _modelVisible = true;

	public Action<EMovementState, EMovementState> onMovementStateChange;

	public int curLandPlanetId;

	public int lastLandPlanetId;

	public float softLandingRecover => 1f - Mathf.Clamp01(softLandingTime);

	public bool inPickMode
	{
		get
		{
			if (actionPick == null)
			{
				return false;
			}
			if (!actionPick.picking)
			{
				return actionPick.pickMode;
			}
			return true;
		}
	}

	public float speed
	{
		get
		{
			if (!player.sailing)
			{
				_lVelocity = rigid.velocity;
			}
			return (float)_lVelocity.magnitude;
		}
	}

	public Vector3 velocity
	{
		get
		{
			if (!player.sailing)
			{
				_lVelocity = rigid.velocity;
			}
			return _lVelocity;
		}
		set
		{
			if (!player.sailing)
			{
				rigid.velocity = value;
			}
			_lVelocity = value;
		}
	}

	public float horzSpeed
	{
		get
		{
			if (!player.sailing)
			{
				_lVelocity = rigid.velocity;
			}
			Vector3 zero = Vector3.zero;
			zero = ((gameData.localPlanet == null) ? base.transform.up : player.position.normalized);
			Vector3 vector = _lVelocity;
			float num = (float)_lVelocity.sqrMagnitude;
			float num2 = zero.x * vector.x + zero.y * vector.y + zero.z * vector.z;
			num2 *= num2;
			float num3 = num - num2;
			if (num3 < 0f)
			{
				num3 = 0f;
			}
			return Mathf.Sqrt(num3);
		}
	}

	public Vector3 horzVelocity
	{
		get
		{
			if (!player.sailing)
			{
				_lVelocity = rigid.velocity;
			}
			Vector3 zero = Vector3.zero;
			zero = ((gameData.localPlanet == null) ? base.transform.up : player.position.normalized);
			Vector3 vector = _lVelocity;
			return vector - zero * (zero.x * vector.x + zero.y * vector.y + zero.z * vector.z);
		}
	}

	public float vertSpeed
	{
		get
		{
			if (!player.sailing)
			{
				_lVelocity = rigid.velocity;
			}
			Vector3 zero = Vector3.zero;
			zero = ((gameData.localPlanet == null) ? base.transform.up : player.position.normalized);
			Vector3 vector = _lVelocity;
			return zero.x * vector.x + zero.y * vector.y + zero.z * vector.z;
		}
	}

	public Vector3 vertVelocity
	{
		get
		{
			if (!player.sailing)
			{
				_lVelocity = rigid.velocity;
			}
			Vector3 zero = Vector3.zero;
			zero = ((gameData.localPlanet == null) ? base.transform.up : player.position.normalized);
			Vector3 vector = _lVelocity;
			return zero * (zero.x * vector.x + zero.y * vector.y + zero.z * vector.z);
		}
	}

	public bool modelVisible
	{
		get
		{
			return _modelVisible;
		}
		set
		{
			_modelVisible = value;
			bool flag = _modelVisible && !gameData.hidePlayerModel && player.isAlive;
			if (flag)
			{
				player.mechaArmorModel._Open();
			}
			else
			{
				player.mechaArmorModel._Close();
			}
			model.gameObject.SetActive(flag);
		}
	}

	public void Init()
	{
		PresetPlayerRotation();
		mainCamera = Camera.main;
		ResetCameraTarget();
		GameCamera.instance.ResetAll3rdPersonCameraPoses();
		cmd = default(CommandState);
		SetCommandStateHeader();
		actionNavi = new PlayerAction_Navigate();
		actionRts = new PlayerAction_Rts();
		actionWalk = new PlayerMove_Walk();
		actionDrift = new PlayerMove_Drift();
		actionFly = new PlayerMove_Fly();
		actionSail = new PlayerMove_Sail();
		actionCombat = new PlayerAction_Combat();
		actionPick = new PlayerAction_Pick();
		actionMine = new PlayerAction_Mine();
		actionBuild = new PlayerAction_Build();
		actionInspect = new PlayerAction_Inspect();
		actionPlant = new PlayerAction_Plant();
		actionDeath = new PlayerAction_Death();
		actions = new PlayerAction[13]
		{
			actionNavi, actionPick, actionRts, actionWalk, actionDrift, actionFly, actionSail, actionCombat, actionMine, actionBuild,
			actionInspect, actionPlant, actionDeath
		};
		PlayerAction[] array = actions;
		for (int i = 0; i < array.Length; i++)
		{
			array[i].Init(player);
		}
		rigid.Sleep();
		rigid.constraints = RigidbodyConstraints.FreezeAll;
		_modelVisible = true;
		curTravelStar = 0;
		onMovementStateChange = (Action<EMovementState, EMovementState>)Delegate.Combine(onMovementStateChange, new Action<EMovementState, EMovementState>(OnMovementChangeForLandCheck));
		OutlineRenderer.onOutlineRender = (Action)Delegate.Combine(OutlineRenderer.onOutlineRender, new Action(player.gizmo.OnOutlineDraw));
	}

	public void SetWhenGameDataReady()
	{
		InitLandPlanetState();
	}

	private void InitLandPlanetState()
	{
		lastLandPlanetId = 0;
		curLandPlanetId = 0;
		if (player.planetId != 0 && player.movementState <= EMovementState.Fly)
		{
			curLandPlanetId = player.planetId;
		}
	}

	public void SetReady()
	{
		uRotationWanted = player.uRotation;
		UpdateRotation();
		turning_raw = 0f;
		rolling = 0f;
		rollmax = 0f;
		rigid.WakeUp();
		softLandingTime = 0f;
		_modelVisible = true;
		if (gameData.localPlanet != null)
		{
			_ = VectorLF3.zero;
			if (gameData.localPlanet != null)
			{
				gameData.localPlanet.GetUniversalVelocityAtLocalPoint(GameMain.gameTime, player.position);
			}
			rigid.constraints = RigidbodyConstraints.FreezeRotation;
			Vector3 forward = base.transform.forward;
			Vector3 normalized = base.transform.localPosition.normalized;
			Vector3 normalized2 = Vector3.Cross(Vector3.Cross(normalized, forward).normalized, normalized).normalized;
			base.transform.localRotation = Quaternion.LookRotation(normalized2, normalized);
			if (player.sailing)
			{
				velocity = Maths.QInvRotateLF(gameData.relativeRot, player.uVelocity);
			}
			else
			{
				velocity = Vector3.zero;
			}
			if (player.movementState == EMovementState.Fly)
			{
				actionFly.targetAltitude = 15f;
			}
		}
		else
		{
			rigid.constraints = RigidbodyConstraints.FreezeAll;
			base.transform.localRotation = Quaternion.identity;
			velocity = player.uVelocity;
		}
		actionBuild.SetReady();
	}

	public Quaternion GetCorrectTransRotation()
	{
		if (gameData.localPlanet == null)
		{
			return Quaternion.identity;
		}
		Vector3 normalized = base.transform.localPosition.normalized;
		Vector3 lhs = Vector3.Cross(normalized, Vector3.up);
		if (lhs.sqrMagnitude < 1E-07f)
		{
			lhs = Vector3.right * normalized.y;
		}
		lhs.Normalize();
		return Quaternion.LookRotation(Vector3.Cross(lhs, normalized).normalized, normalized);
	}

	public Quaternion ResetTransRotation()
	{
		if (gameData.localPlanet == null)
		{
			base.transform.localRotation = Quaternion.identity;
			rigid.rotation = Quaternion.identity;
			UpdateRotation();
			turning_raw = 0f;
			rolling = 0f;
			rollmax = 0f;
			return Quaternion.identity;
		}
		Vector3 normalized = base.transform.localPosition.normalized;
		Vector3 lhs = Vector3.Cross(normalized, Vector3.up);
		if (lhs.sqrMagnitude < 1E-07f)
		{
			lhs = Vector3.right * normalized.y;
		}
		lhs.Normalize();
		Quaternion quaternion = Quaternion.LookRotation(Vector3.Cross(lhs, normalized).normalized, normalized);
		base.transform.localRotation = quaternion;
		rigid.WakeUp();
		rigid.rotation = quaternion;
		UpdateRotation();
		turning_raw = 0f;
		rolling = 0f;
		rollmax = 0f;
		return quaternion;
	}

	public void Free()
	{
		if (actions != null)
		{
			PlayerAction[] array = actions;
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Free();
			}
			actions = null;
		}
		onMovementStateChange = null;
		OutlineRenderer.onOutlineRender = null;
	}

	public void GameTick(long time)
	{
		UpdateEnvironment();
		SetCommandStateHeader();
		UpdateCommandState();
		GetInput();
		HandleBaseInput();
		ClearForce();
		ApplyGravity();
		rigidbodySleep = false;
		EMovementState eMovementState = (movementStateInFrame = player.movementState);
		velocityOnLanding = Vector3.zero;
		actionBuild.model.EarlyGameTickIgnoreActive();
		for (int i = 0; i < actions.Length; i++)
		{
			DeepProfiler.BeginSample(DPEntry.Icarus, -1, 30 + i);
			try
			{
				actions[i].GameTick(time);
			}
			catch (Exception message)
			{
				Debug.LogError(message);
			}
			DeepProfiler.EndSample(-1, -2L);
		}
		actionBuild.model.LateGameTickIgnoreActive();
		ApplyLocalForce();
		UpdateRotation();
		RigidbodySafer();
		UpdatePhysicsDirect();
		UpdateTracker();
		player.movementState = movementStateInFrame;
		if (movementStateInFrame != eMovementState)
		{
			NotifyMovementStateChange(eMovementState, player.movementState);
		}
		if (velocityOnLanding.sqrMagnitude > 0f)
		{
			velocity = velocityOnLanding;
		}
		if (DSPGame.IsMenuDemo && !DSPGame.IsCombatCutscene)
		{
			modelVisible = false;
			base.gameObject.SetActive(value: false);
		}
	}

	private void UpdateTracker()
	{
		if (posTracker != null)
		{
			posTracker.localPosition = player.uPosition * 0.00025;
			posTracker.localRotation = player.uRotation;
		}
		if (velTracker != null && player.uVelocity.magnitude > 0.009999999776482582)
		{
			velTracker.rotation = Quaternion.LookRotation(player.uVelocity);
		}
	}

	private void UpdateEnvironment()
	{
		if (gameData.localPlanet == null)
		{
			player.movementState = EMovementState.Sail;
		}
		if (player.warpCommand)
		{
			player.warpState += 0.0055655558f;
			if (player.warpState > 1f)
			{
				player.warpState = 1f;
			}
		}
		else
		{
			player.warpState -= 0.06667667f;
			if (player.warpState <= 0f)
			{
				player.warpState = 0f;
			}
		}
	}

	private void SetCommandStateHeader()
	{
		PlanetData localPlanet = gameData.localPlanet;
		cmd.onPlanet = localPlanet?.factoryLoaded ?? false;
		if (cmd.onPlanet)
		{
			cmd.planetData = gameData.localPlanet;
			cmd.factory = player.factory;
			cmd.planetTrans = player.planetTrans;
			cmd.raycast = gameData.localPlanet.physics.raycastLogic;
		}
		else
		{
			cmd.planetData = null;
			cmd.factory = null;
			cmd.planetTrans = null;
			cmd.raycast = null;
		}
		cmd.origin = player.position;
	}

	private void UpdateCommandState()
	{
		if (!player.isAlive)
		{
			player.SetHandItems(0, 0);
			cmd.SetNoneCommand();
			player.gizmo.SetMouseOverTarget(EObjectType.None, 0);
			return;
		}
		if (VFInput.inFullscreenGUI || VFInput.inScreenshotMode)
		{
			actionPick.pickMode = false;
			actionPick.picking = false;
			actionCombat.manualAttacking = false;
		}
		else
		{
			actionPick.picking = actionPick.pickMode && VFInput.rtsConfirm.pressing;
			actionCombat.manualAttacking = player.combatState && VFInput.rtsConfirm.pressing;
		}
		if (actionPick.picking)
		{
			player.SetHandItems(0, 0);
		}
		if (player.inhandItemId > 0)
		{
			ItemProto itemProto = LDB.items.Select(player.inhandItemId);
			if (itemProto != null)
			{
				if (cmd.type == ECommand.Plant)
				{
					actionPlant.SetNoneMode();
				}
				bool flag = false;
				flag = itemProto.CanBuild && VFInput.readyToBuild;
				if (player.planetData != null)
				{
					bool buildInGas = itemProto.BuildInGas;
					bool flag2 = ((player.planetData.type == EPlanetType.Gas) ? buildInGas : (!buildInGas));
					flag = flag && flag2;
				}
				cmd.type = (flag ? ECommand.Build : ECommand.Hand);
				cmd.mode = ((cmd.type == ECommand.Build) ? itemProto.BuildMode : 0);
				if (cmd.refId != player.inhandItemId)
				{
					cmd.refId = player.inhandItemId;
					cmd.stage = 0;
					cmd.state = 0;
				}
				if (cmd.type == ECommand.Hand && player.inhandItemCount == 0)
				{
					player.SetHandItems(0, 0);
				}
			}
			else
			{
				player.SetHandItems(0, 0);
			}
			actionPick.pickMode = false;
		}
		else if (actionPlant.handVeinProtoId > 0 || actionPlant.handVegeProtoId > 0 || actionPlant.removalMode)
		{
			player.SetHandItems(0, 0);
			cmd.type = ECommand.Plant;
		}
		else if (cmd.type == ECommand.Hand || !VFInput.readyToBuild)
		{
			cmd.type = ECommand.None;
			cmd.mode = 0;
			cmd.state = 0;
			cmd.refId = 0;
			cmd.stage = 0;
		}
		else if (cmd.type == ECommand.Build)
		{
			if (cmd.mode > 0)
			{
				cmd.mode = 0;
			}
			if (actionBuild.blueprintMode == EBlueprintMode.None)
			{
				cmd.refId = 0;
				cmd.stage = 0;
			}
		}
		if (VFInput.readyToBuild && VFInput._buildModeKey)
		{
			if (cmd.type != ECommand.Build && VFInput.inScreen)
			{
				VFInput.UseBuildKey();
				if (player.inhandItemId > 0)
				{
					player.SetHandItems(0, 0);
				}
				cmd.type = ECommand.Build;
			}
			actionPick.pickMode = false;
			actionPick.picking = false;
		}
		else if (VFInput.readyToEnterBlueprintMode && VFInput.inScreen)
		{
			if (VFInput._copyBlueprintKey)
			{
				bool flag3 = UIGame.viewMode == EViewMode.Globe;
				if (flag3)
				{
					GameCamera.instance.SyncBlueprintModeByPlanetMode();
					UIRoot.instance.uiGame.globemap.CloseImmediate();
					VFInput.readyToBuild = true;
				}
				OpenBlueprintCopyMode(!flag3);
			}
			else if (VFInput._pasteBlueprintKey && GameMain.history.blueprintLimit > 0)
			{
				if (BlueprintData.IsNullOrEmpty(actionBuild.blueprintClipboard))
				{
					UIRoot.instance.uiGame.OpenBlueprintBrowser();
				}
				else
				{
					bool flag4 = UIGame.viewMode == EViewMode.Globe;
					if (flag4)
					{
						GameCamera.instance.SyncBlueprintModeByPlanetMode();
						UIRoot.instance.uiGame.globemap.CloseImmediate();
						VFInput.readyToBuild = true;
					}
					if (actionBuild.blueprintMode == EBlueprintMode.Copy && !BlueprintData.IsNullOrEmpty(actionBuild.blueprintCopyTool.blueprint))
					{
						OpenBlueprintPasteMode(actionBuild.blueprintCopyTool.blueprint, actionBuild.blueprintCopyTool.blueprintPath, !flag4);
					}
					else
					{
						OpenBlueprintPasteMode(null, "", !flag4);
					}
				}
			}
		}
		if (VFInput.readyToBuild || VFInput.inScreenshotMode)
		{
			if (!actionPick.pickMode && (cmd.type == ECommand.None || cmd.type == ECommand.Move || cmd.type == ECommand.Follow || cmd.type == ECommand.Mine))
			{
				if (!VFInput.inScreenshotMode)
				{
					if (cmd.raycast.castEnemy.id != 0)
					{
						cmd.type = ECommand.Follow;
						cmd.target = cmd.raycast.castObjectPos;
						cmd.test = cmd.raycast.castHit.point;
						if (cmd.raycast.castCollider.objId == 0)
						{
							player.gizmo.SetMouseOverTarget(EObjectType.Enemy, cmd.raycast.castEnemy.id);
						}
						else
						{
							player.gizmo.SetMouseOverTarget(cmd.raycast.castCollider.objType, cmd.raycast.castCollider.objId);
						}
					}
					else if (cmd.raycast.castEnemyBaseId > 0)
					{
						player.gizmo.SetMouseOverTarget(EObjectType.Enemy, 0, cmd.raycast.castEnemyBaseId, cmd.raycast.castEnemyFormId);
					}
					else if (cmd.raycast.castVege.id != 0 || cmd.raycast.castVein.id != 0)
					{
						cmd.type = ECommand.Mine;
						cmd.target = cmd.raycast.castObjectPos;
						cmd.test = cmd.raycast.castHit.point;
						player.gizmo.SetMouseOverTarget(cmd.raycast.castCollider.objType, cmd.raycast.castCollider.objId);
					}
					else if (cmd.raycast.castEntity.id != 0 || cmd.raycast.castPrebuild.id != 0)
					{
						cmd.type = ECommand.Follow;
						cmd.target = cmd.raycast.castObjectPos;
						cmd.test = cmd.raycast.castHit.point;
						player.gizmo.SetMouseOverTarget(cmd.raycast.castCollider.objType, cmd.raycast.castCollider.objId);
					}
					else
					{
						if (Physics.Raycast(mainCamera.ScreenPointToRay(Input.mousePosition), out var hitInfo, 800f, 8720, QueryTriggerInteraction.Collide))
						{
							cmd.type = ECommand.Move;
							cmd.test = (cmd.target = hitInfo.point);
						}
						else
						{
							cmd.type = ECommand.None;
							cmd.test = (cmd.target = Vector3.zero);
						}
						player.gizmo.SetMouseOverTarget(EObjectType.None, 0);
					}
				}
				else
				{
					if (Physics.Raycast(mainCamera.ScreenPointToRay(Input.mousePosition), out var hitInfo2, 800f, 8720, QueryTriggerInteraction.Collide))
					{
						cmd.type = ECommand.Move;
						cmd.test = (cmd.target = hitInfo2.point);
					}
					else
					{
						cmd.type = ECommand.None;
						cmd.test = (cmd.target = Vector3.zero);
					}
					player.gizmo.SetMouseOverTarget(EObjectType.None, 0);
				}
				cmd.mode = 0;
				cmd.state = 0;
				cmd.stage = 0;
				cmd.refId = 0;
			}
			else if (cmd.type == ECommand.Build)
			{
				if (!VFInput.inScreenshotMode)
				{
					if (actionBuild.activeTool == null)
					{
						if (actionBuild.noneTool.castObjectId > 0)
						{
							player.gizmo.SetMouseOverTarget(EObjectType.None, actionBuild.noneTool.castObjectId);
						}
						else if (actionBuild.noneTool.castObjectId < 0)
						{
							player.gizmo.SetMouseOverTarget(EObjectType.Prebuild, -actionBuild.noneTool.castObjectId);
						}
						else
						{
							player.gizmo.SetMouseOverTarget(EObjectType.None, 0);
						}
					}
					else
					{
						player.gizmo.SetMouseOverTarget(EObjectType.None, 0);
					}
				}
				else
				{
					cmd.SetNoneCommand();
					cmd.target = Vector3.zero;
					cmd.test = Vector3.zero;
					player.gizmo.SetMouseOverTarget(EObjectType.None, 0);
				}
			}
			else if (cmd.type == ECommand.Plant)
			{
				if (VFInput.inScreenshotMode)
				{
					cmd.SetNoneCommand();
				}
				player.gizmo.SetMouseOverTarget(EObjectType.None, 0);
			}
			if (inPickMode)
			{
				player.gizmo.SetMouseOverTarget(EObjectType.None, 0);
			}
		}
		else
		{
			if (cmd.type != ECommand.Hand)
			{
				cmd.SetNoneCommand();
				cmd.target = Vector3.zero;
				cmd.test = Vector3.zero;
			}
			if (player.inhandItemId > 0 && player.inhandItemCount == 0)
			{
				player.SetHandItems(0, 0);
			}
			player.gizmo.SetMouseOverTarget(EObjectType.None, 0);
		}
	}

	private void GetInput()
	{
		input0 = Vector4.zero;
		input1 = Vector4.zero;
		if (VFInput.inFullscreenGUI || gameData.disableController || !player.isAlive)
		{
			return;
		}
		UIZScreen zScreen = UIRoot.instance.uiGame.zScreen;
		Camera worldCamera = UIRoot.instance.overlayCanvas.worldCamera;
		Vector3 pos = worldCamera.WorldToScreenPoint(zScreen.targetCursor.transform.position);
		fwdRay = GameCamera.main.ScreenPointToRay(pos);
		aimRay = fwdRay;
		if (zScreen.active)
		{
			Vector3 pos2 = worldCamera.WorldToScreenPoint(zScreen.cursorTrans.position);
			aimRay = GameCamera.main.ScreenPointToRay(pos2);
		}
		aimRayUOrigin = gameData.relativePos + Maths.QRotateLF(gameData.relativeRot, aimRay.origin);
		aimRayUDir = Maths.QRotateLF(gameData.relativeRot, aimRay.direction);
		if (UIGame.viewMode < EViewMode.Globe)
		{
			if ((bool)VFInput._moveLeft)
			{
				input0.x -= 1f;
			}
			if ((bool)VFInput._moveRight)
			{
				input0.x += 1f;
			}
			if ((bool)VFInput._moveForward)
			{
				input0.y += 1f;
			}
			if ((bool)VFInput._moveBackward)
			{
				input0.y -= 1f;
			}
			input0.Normalize();
			input0.z = (VFInput._jump.onDown ? 1f : 0f);
			if ((bool)VFInput._rollLeft)
			{
				input1.x -= 1f;
			}
			if ((bool)VFInput._rollRight)
			{
				input1.x += 1f;
			}
			if ((bool)VFInput._pullUp)
			{
				input1.y += 1f;
			}
			if ((bool)VFInput._pushDown)
			{
				input1.y -= 1f;
			}
			fwdRayUOrigin = gameData.relativePos + Maths.QRotateLF(gameData.relativeRot, fwdRay.origin);
			fwdRayUDir = Maths.QRotateLF(gameData.relativeRot, fwdRay.direction);
		}
	}

	private void HandleBaseInput()
	{
		_ = cmd.type;
		_ = 1;
		if (cmd.type != ECommand.Follow && cmd.type != ECommand.Mine)
		{
			if (cmd.type == ECommand.Hand)
			{
				if (VFInput._putBackItems && VFInput.mouseInStorage == null && !UIBlockZone.blocked)
				{
					player.SetHandItems(0, 0);
					cmd.type = ECommand.None;
					cmd.mode = 0;
					cmd.stage = 0;
					cmd.state = 0;
					cmd.refId = 0;
				}
			}
			else
			{
				_ = cmd.type;
				_ = 5;
			}
		}
		if (player.inhandItemId > 0 && player.inhandItemCount > 0 && VFInput.discardItem.onDown)
		{
			if (VFInput.shift)
			{
				player.SetHandItemId_Unsafe(0);
				player.SetHandItemCount_Unsafe(0);
				player.SetHandItemInc_Unsafe(0);
			}
			else
			{
				player.ThrowHandItems();
			}
		}
		actionBuild.UpdateBuildTarget();
	}

	public void ClearForce()
	{
		_lForce = VectorLF3.zero;
	}

	public void AddLocalForce(Vector3 force)
	{
		_lForce += (VectorLF3)force;
	}

	public void AddLocalForce(VectorLF3 force)
	{
		_lForce += force;
	}

	public void ApplyLocalForce()
	{
		if (!player.sailing)
		{
			float num = Mathf.Clamp(Time.fixedDeltaTime, 1f / 60f, 0.050000004f);
			rigid.AddForce(_lForce * num, ForceMode.VelocityChange);
		}
	}

	public void UpdatePhysicsDirect()
	{
		if (player.sailing)
		{
			if (gameData.localPlanet != null)
			{
				Vector3 vector = Maths.QInvRotateLF(gameData.relativeRot, player.uPosition - gameData.relativePos);
				float magnitude = vector.magnitude;
				if (magnitude - gameData.localPlanet.realRadius < 5f)
				{
					float num = gameData.localPlanet.data.QueryModifiedHeight(vector) * gameData.localPlanet.scale;
					if (magnitude < num)
					{
						vector *= num / magnitude;
					}
					player.uPosition = gameData.relativePos + (VectorLF3)(gameData.relativeRot * vector);
				}
				_lVelocity = Quaternion.Inverse(gameData.relativeRot) * (player.uVelocity - gameData.localPlanet.GetUniversalVelocityAtLocalPoint(GameMain.gameTime, vector));
				player.transform.localPosition = vector;
				rigid.position = vector;
			}
			else
			{
				_lVelocity = player.uVelocity;
				base.transform.localPosition = Vector3.zero;
				rigid.position = Vector3.zero;
			}
			rigid.velocity = Vector3.zero;
			softLandingTime = 1.2f;
		}
		else
		{
			VectorLF3 vectorLF = VectorLF3.zero;
			if (gameData.localPlanet != null)
			{
				vectorLF = gameData.localPlanet.GetUniversalVelocityAtLocalPoint(GameMain.gameTime, player.position);
			}
			_lVelocity = rigid.velocity;
			player.uPosition = gameData.relativePos + Maths.QRotateLF(gameData.relativeRot, player.position);
			player.uVelocity = Maths.QRotateLF(gameData.relativeRot, _lVelocity) + vectorLF;
			softLandingTime -= 1f / 60f;
			if (softLandingTime < 0f)
			{
				softLandingTime = 0f;
			}
		}
		rigid.constraints = ((gameData.localPlanet == null) ? RigidbodyConstraints.FreezeAll : RigidbodyConstraints.FreezeRotation);
	}

	public void SleepRigidBody()
	{
		rigidbodySleep = true;
	}

	private void RigidbodySafer()
	{
		bool flag = true;
		if (gameData.localPlanet != null)
		{
			float num = gameData.localPlanet.realRadius;
			if (gameData.localPlanet.type != EPlanetType.Gas)
			{
				num = gameData.localPlanet.data.QueryModifiedHeight(player.position);
			}
			float magnitude = player.position.magnitude;
			if (magnitude < num - 2f && magnitude > 0f)
			{
				player.position = player.position / magnitude * (num + 0.1f);
				rigid.position = player.position;
				velocity = Vector3.zero;
			}
			Vector3 origin = base.transform.localPosition + base.transform.localPosition.normalized;
			Vector3 direction = -origin.normalized;
			float num2 = 1f;
			if (Physics.Raycast(new Ray(origin, direction), out var hitInfo, 2f, 8704, QueryTriggerInteraction.Collide))
			{
				num2 = hitInfo.distance - 1f;
			}
			if (num2 < -0.01f)
			{
				flag = false;
			}
		}
		if (rigidbodySleep && flag)
		{
			if (!rigid.IsSleeping())
			{
				rigid.Sleep();
			}
		}
		else if (rigid.IsSleeping())
		{
			rigid.WakeUp();
		}
	}

	private void UpdateRotation()
	{
		Quaternion quaternion = gameData.localPlanet?.runtimeRotation ?? Quaternion.identity;
		_ = model.localEulerAngles;
		if (player.sailing)
		{
			VectorLF3 visual_uvel = actionSail.visual_uvel;
			visual_uvel += (VectorLF3)(player.uRotation * new Vector3(0f, 0f, 0.01f));
			if (!gameData.disableController && player.isAlive)
			{
				uRotationWanted = Quaternion.LookRotation(visual_uvel, Quaternion.Slerp(player.uRotation, actionSail.sailPoser.targetURot, (float)actionSail.input_aff_0) * Vector3.up);
				player.uRotation = Quaternion.Slerp(player.uRotation, uRotationWanted, 0.15f);
			}
			model.rotation = Quaternion.Inverse(quaternion) * player.uRotation;
			return;
		}
		Vector3 forward = horzVelocity;
		if (player.currentOrder != null && (player.currentOrder.type == EOrderType.Mine || player.currentOrder.type == EOrderType.Build || player.currentOrder.type == EOrderType.Attack))
		{
			Vector3 vector = player.currentOrder.objPos - player.position;
			Vector3 vector2 = player.currentOrder.objPos - player.currentOrder.target;
			if (vector.sqrMagnitude < vector2.sqrMagnitude * 1.5f)
			{
				forward = vector;
			}
		}
		forward += model.forward * 0.01f;
		if (!gameData.disableController && player.isAlive)
		{
			uRotationWanted = quaternion * Quaternion.LookRotation(forward, player.position);
			player.uRotation = Quaternion.Slerp(player.uRotation, uRotationWanted, (player.movementState > EMovementState.Walk) ? 0.15f : 0.25f);
		}
		model.rotation = Quaternion.Inverse(quaternion) * player.uRotation;
		Vector3 localEulerAngles = model.localEulerAngles;
		localEulerAngles.x = (localEulerAngles.z = 0f);
		float num = 0.03f;
		if (player.movementState >= EMovementState.Fly)
		{
			num = 0.03f;
		}
		else if (player.movementState == EMovementState.Drift)
		{
			num = 0.03f;
		}
		float num2 = turning_raw;
		num2 = ((!(num2 > 0f)) ? Mathf.Min(0f, num2 + 2f) : Mathf.Max(0f, num2 - 2f));
		num2 *= Mathf.Clamp01(horzSpeed);
		num += 0.1f * Mathf.Clamp01(1f - horzSpeed);
		rolling = Mathf.Lerp(rolling, Mathf.Clamp(num2 / 60f, -1f, 1f), num);
		float num3 = Mathf.Pow(Mathf.Abs(rolling), 0.8f) * Mathf.Sign(rolling);
		if (player.movementState == EMovementState.Fly)
		{
			float t = 1f;
			if (GameMain.localPlanet != null)
			{
				t = Mathf.Clamp01((player.position.magnitude - GameMain.localPlanet.realRadius - 7f) * 0.15f);
			}
			rollmax = Mathf.Lerp(rollmax, Mathf.Lerp(20f, 40f, t), 0.15f);
		}
		else if (player.movementState == EMovementState.Drift)
		{
			rollmax = Mathf.Lerp(rollmax, 30f, 0.15f);
		}
		else if (player.movementState == EMovementState.Walk)
		{
			rollmax = Mathf.Lerp(rollmax, 20f, 0.15f);
		}
		localEulerAngles.z = num3 * (0f - rollmax);
		model.localEulerAngles = localEulerAngles;
	}

	public void ApplyGamePauseState(bool isPaused)
	{
		if (isPaused)
		{
			if (!_pauseState)
			{
				_vel_before_pause = rigid.velocity;
				rigid.Sleep();
			}
		}
		else if (_pauseState)
		{
			rigid.WakeUp();
			rigid.velocity = _vel_before_pause;
		}
		_pauseState = isPaused;
	}

	private void ApplyGravity()
	{
		VectorLF3 v = VectorLF3.zero;
		if (GameMain.localStar != null)
		{
			StarData localStar = GameMain.localStar;
			double num = 0.0;
			VectorLF3 zero = VectorLF3.zero;
			for (int i = 0; i < localStar.planetCount; i++)
			{
				PlanetData planetData = localStar.planets[i];
				VectorLF3 vectorLF = planetData.uPosition - player.uPosition;
				double magnitude = vectorLF.magnitude;
				if (magnitude > 1.0)
				{
					double y = Math.Max((5000f + planetData.realRadius - (float)magnitude) / 2500f, 0f);
					double num2 = Math.Pow(11.0, y) - 1.0;
					VectorLF3 vectorLF2 = vectorLF / magnitude;
					double num3 = magnitude / (double)planetData.realRadius;
					double num4 = num3 * 0.800000011920929;
					double num5 = ((num3 < 1.0) ? num3 : (1.0 / (num4 * num4)));
					if (num5 > 1.0)
					{
						num5 = 1.0;
					}
					double num6 = Math.Sqrt(planetData.realRadius) * 3.5;
					zero += vectorLF2 * (num6 * num5 * num2);
					num += num2;
				}
			}
			VectorLF3 vectorLF3 = localStar.uPosition - player.uPosition;
			double num7 = vectorLF3.magnitude;
			if (num7 > 1.0)
			{
				double num8 = 1.0;
				VectorLF3 vectorLF4 = vectorLF3 / num7;
				double num9 = 64000000000000.0 * (double)localStar.mass * 1.3538551990520382E-06 * 4.0;
				if (num7 < (double)localStar.physicsRadius)
				{
					num7 = localStar.physicsRadius;
				}
				VectorLF3 vectorLF5 = vectorLF4 * (num9 / (num7 * num7));
				zero += vectorLF5;
				num += num8;
			}
			v = zero / num;
		}
		if (v.sqrMagnitude > 1E-06)
		{
			universalGravity = v;
			localGravity = Maths.QInvRotateLF(gameData.relativeRot, v);
		}
		else
		{
			universalGravity = VectorLF3.zero;
			localGravity = Vector3.zero;
		}
		if (!player.sailing && !gameData.disableController && player.isAlive)
		{
			AddLocalForce(localGravity);
		}
		Debug.DrawRay(base.transform.localPosition, localGravity * 0.1f, Color.white);
		if (gameData.localPlanet != null)
		{
			Vector3 forward = base.transform.forward;
			Vector3 normalized = base.transform.localPosition.normalized;
			Vector3 normalized2 = Vector3.Cross(Vector3.Cross(normalized, forward).normalized, normalized).normalized;
			base.transform.localRotation = Quaternion.LookRotation(normalized2, normalized);
		}
		else
		{
			base.transform.localRotation = Quaternion.identity;
		}
	}

	private void PresetPlayerRotation()
	{
		Vector3 normalized = base.transform.localPosition.normalized;
		if (normalized.y < 0.9999f && normalized.y > -0.9999f)
		{
			base.transform.forward = Vector3.down;
		}
		else
		{
			base.transform.forward = Vector3.forward;
		}
	}

	public void SetDesireUPosition(VectorLF3 uPos)
	{
		desireUPos = uPos;
	}

	private void ResetCameraTarget()
	{
		player.cameraTarget.localPosition = Vector3.zero;
		player.cameraTarget.localRotation = Quaternion.identity;
		player.buildTarget.localPosition = Vector3.zero;
		player.buildTarget.localRotation = Quaternion.identity;
	}

	private void SetCameraTarget()
	{
		if ((bool)VFInput._multiOrdering && player.currentOrder != null)
		{
			cameraTargetLock = true;
		}
		else
		{
			cameraTargetLock = false;
		}
		if (player.sailing || cmd.type == ECommand.Build)
		{
			cameraTargetLock = false;
		}
		if (cameraTargetLockExternal)
		{
			cameraTargetLock = true;
		}
		if (cameraTargetLock)
		{
			player.cameraTarget.position = memCameraTargetPos;
			player.cameraTarget.rotation = memCameraTargetRot;
		}
		else
		{
			if (!player.isAlive && !player.respawning)
			{
				Vector3 target = Maths.QInvRotate(GameMain.data.relativeRot, player.mechaArmorModel.wreckagesCenterUPos - GameMain.data.relativePos);
				player.cameraTarget.position = Lerp.Tween(player.cameraTarget.position, target, 13f);
			}
			else if (gameData.localPlanet != null)
			{
				Vector3 forward = base.transform.forward;
				Vector3 normalized = player.position.normalized;
				Vector3 normalized2 = Vector3.Cross(Vector3.Cross(normalized, forward).normalized, normalized).normalized;
				player.cameraTarget.localPosition = Lerp.Tween(player.cameraTarget.localPosition, Vector3.zero, 13f);
				player.cameraTarget.rotation = Quaternion.LookRotation(normalized2, normalized);
			}
			else
			{
				player.cameraTarget.localPosition = Lerp.Tween(player.cameraTarget.localPosition, Vector3.zero, 13f);
				player.cameraTarget.localRotation = Lerp.Tween(player.cameraTarget.localRotation, Quaternion.identity, 13f);
			}
			memCameraTargetPos = player.cameraTarget.position;
			memCameraTargetRot = player.cameraTarget.rotation;
		}
		if (operationWhenBuild)
		{
			player.buildTarget.position = player.cameraTarget.position;
			player.buildTarget.rotation = player.cameraTarget.rotation;
		}
	}

	private void FixedUpdate()
	{
		if (!player.isAlive)
		{
			player.timeSinceKilled++;
			if (player.timeSinceKilled > 65536)
			{
				player.timeSinceKilled = 65536;
			}
		}
	}

	private void LateUpdate()
	{
		DeepProfiler.BeginSample(DPEntry.Icarus, -1, 102L);
		rigid.interpolation = ((!player.sailing && FPSController.currentUPS < 27.0 && !VFInput.inFullscreenGUI) ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None);
		rigid.collisionDetectionMode = ((!player.sailing && FPSController.currentUPS < 13.0 && _lVelocity.sqrMagnitude > 0.01) ? CollisionDetectionMode.Continuous : CollisionDetectionMode.Discrete);
		bool flag = _modelVisible && !gameData.hidePlayerModel && player.isAlive;
		if (flag)
		{
			player.mechaArmorModel._Open();
		}
		else
		{
			player.mechaArmorModel._Close();
		}
		model.gameObject.SetActive(flag);
		if (!player.isAlive && !player.sailing)
		{
			velocity = Vector3.zero;
			rigid.velocity = Vector3.zero;
		}
		DeepProfiler.EndSample(-1, -2L);
		if (!GameMain.isRunning || GameMain.isPaused || GameMain.isFullscreenPaused)
		{
			return;
		}
		DeepProfiler.BeginSample(DPEntry.Icarus, -1, 102L);
		SetCameraTarget();
		if (gameData.localPlanet != null)
		{
			float num = gameData.localPlanet.realRadius - 10f;
			if (base.transform.localPosition.sqrMagnitude < num * num)
			{
				base.transform.localPosition = base.transform.localPosition.normalized * num;
				velocity = Vector3.zero;
			}
		}
		if (desireUPos.magnitude > 0.10000000149011612)
		{
			player.uPosition = desireUPos;
			desireUPos = VectorLF3.zero;
		}
		else if (actionSail.sailCounter < 5)
		{
			player.uPosition = gameData.relativePos + Maths.QRotateLF(gameData.relativeRot, player.position);
		}
		player.gizmo.DetermineOutlineDrawing();
		DeepProfiler.EndSample(-1, -2L);
	}

	public void OpenBlueprintCopyMode(bool resetBlueprintCamera = true)
	{
		if (GameMain.history.blueprintLimit != 0 && (gameData.localPlanet == null || gameData.localPlanet.gasItems == null || gameData.localPlanet.gasItems.Length == 0))
		{
			resetBlueprintCamera &= actionBuild.blueprintMode == EBlueprintMode.None;
			if (actionBuild.blueprintMode != EBlueprintMode.Copy)
			{
				actionBuild.Close();
			}
			if (player.inhandItemId > 0)
			{
				player.SetHandItems(0, 0);
			}
			cmd.SetNoneCommand();
			cmd.type = ECommand.Build;
			actionBuild.blueprintMode = EBlueprintMode.Copy;
			actionPick.pickMode = false;
			actionPick.picking = false;
			player.combatState = false;
			UIRoot.instance.uiGame.ShutAllFunctionWindow();
			if (resetBlueprintCamera)
			{
				GameCamera.instance.ResetBlueprintPoser();
			}
		}
	}

	public void OpenBlueprintPasteMode(BlueprintData blueprint, string fullPath, bool resetBlueprintCamera = true)
	{
		if (GameMain.history.blueprintLimit == 0 || (actionBuild.blueprintMode == EBlueprintMode.Copy && actionBuild.blueprintCopyTool.hasErrorInserterData))
		{
			return;
		}
		resetBlueprintCamera &= actionBuild.blueprintMode == EBlueprintMode.None;
		if (blueprint == null)
		{
			blueprint = actionBuild.blueprintClipboard;
		}
		BlueprintData blueprint2 = blueprint.Clone();
		if (!BlueprintData.IsNullOrEmpty(blueprint2) && (gameData.localPlanet == null || gameData.localPlanet.gasItems == null || gameData.localPlanet.gasItems.Length == 0))
		{
			if (actionBuild.blueprintMode != EBlueprintMode.Paste)
			{
				actionBuild.Close();
				actionBuild.Open();
			}
			actionBuild.blueprintClipboard = blueprint;
			if (player.inhandItemId > 0)
			{
				player.SetHandItems(0, 0);
			}
			cmd.SetNoneCommand();
			cmd.type = ECommand.Build;
			if (!actionBuild.blueprintPasteTool.useReforms && blueprint.buildings.Length == 0 && blueprint.reformData.reformCount > 0)
			{
				actionBuild.blueprintPasteTool.useReforms = true;
			}
			actionBuild.blueprintPasteTool.blueprint = blueprint2;
			actionBuild.blueprintPasteTool.ResetDragboxSize(_resetYaw: true, _resetAnchorType: true);
			actionBuild.blueprintPasteTool.blueprintPath = fullPath;
			actionBuild.blueprintMode = EBlueprintMode.Paste;
			actionBuild.blueprintPasteTool.RefreshPreviewReformColor();
			actionBuild.blueprintPasteTool.ResetStates();
			actionPick.pickMode = false;
			actionPick.picking = false;
			player.combatState = false;
			actionBuild.blueprintPasteTool.RefreshBlueprintUI();
			UIRoot.instance.uiGame.ShutAllFunctionWindow();
			if (resetBlueprintCamera)
			{
				GameCamera.instance.ResetBlueprintPoser();
			}
		}
	}

	public void NotifyMovementStateChange(EMovementState before, EMovementState after)
	{
		if (onMovementStateChange != null)
		{
			onMovementStateChange(before, after);
		}
	}

	private void OnMovementChangeForLandCheck(EMovementState before, EMovementState after)
	{
		if (player.planetId <= 0)
		{
			return;
		}
		if (before >= EMovementState.Sail && after <= EMovementState.Fly)
		{
			curLandPlanetId = player.planetId;
			if (player.planetData.factory != null)
			{
				player.planetData.factory.landed = true;
			}
			if (GameMain.gameScenario != null)
			{
				GameMain.gameScenario.NotifyOnLandPlanet(player.planetData);
			}
		}
		else if (before <= EMovementState.Fly && after >= EMovementState.Sail)
		{
			lastLandPlanetId = curLandPlanetId;
			curLandPlanetId = 0;
			if (GameMain.gameScenario != null)
			{
				GameMain.gameScenario.NotifyOnLaunchFromPlanet(player.planetData);
			}
		}
	}

	public void Kill()
	{
		velocity = Vector3.zero;
		rigid.velocity = Vector3.zero;
		ClearForce();
	}

	public void NotifyOnTravelToStar(StarData starData)
	{
		if (GameMain.gameScenario != null)
		{
			GameMain.gameScenario.NotifyOnTravelToStar(starData);
		}
	}

	private void OnCollisionEnter(Collision collision)
	{
		HandleCollision(collision, stay: false);
	}

	private void OnCollisionStay(Collision collision)
	{
		HandleCollision(collision, stay: true);
	}

	private void HandleCollision(Collision collision, bool stay)
	{
		if (!(collision.collider != null) || collision.gameObject.layer == 9)
		{
			return;
		}
		PlanetFactory localLoadedPlanetFactory = gameData.localLoadedPlanetFactory;
		if (localLoadedPlanetFactory == null)
		{
			return;
		}
		PlanetPhysics physics = localLoadedPlanetFactory.planet.physics;
		int colId = physics.nearColliderLogic.FindColliderId(collision.collider);
		ref ColliderData colliderDataRef = ref physics.GetColliderDataRef(colId);
		if (colliderDataRef.objType != EObjectType.Vegetable || colliderDataRef.objId <= 0)
		{
			return;
		}
		ref VegeData reference = ref localLoadedPlanetFactory.vegePool[colliderDataRef.objId];
		if (reference.id != colliderDataRef.objId)
		{
			return;
		}
		float num = (float)(LDB.models.modelArray[reference.modelIndex].HpMax / 100) / 8f + 0.25f;
		Vector3 relativeVelocity = collision.relativeVelocity;
		Vector3 forward = mainCamera.transform.forward;
		Vector3 normalized = player.position.normalized;
		Vector3 normalized2 = Vector3.Cross(normalized, forward).normalized;
		forward = Vector3.Cross(normalized2, normalized);
		Vector3 vector = (forward * input0.y + normalized2 * input0.x) * mecha.walkSpeed;
		OrderNode currentOrder = player.currentOrder;
		if (currentOrder != null)
		{
			Vector3 rhs = currentOrder.target - player.position;
			float magnitude = rhs.magnitude;
			rhs = Vector3.Cross(Vector3.Cross(normalized, rhs).normalized, normalized).normalized;
			Vector3 vector2 = rhs * mecha.walkSpeed;
			vector += vector2 * Mathf.Clamp01(magnitude * 0.15f);
		}
		relativeVelocity += vector * Mathf.Clamp01(1.1f - relativeVelocity.magnitude * 0.7f);
		float num2 = 0f;
		for (int i = 0; i < collision.contactCount; i++)
		{
			float num3 = Mathf.Abs(Vector3.Dot(relativeVelocity, collision.contacts[i].normal));
			num2 += num3;
		}
		if (num2 > relativeVelocity.magnitude)
		{
			num2 = relativeVelocity.magnitude;
		}
		num2 -= num;
		if (num2 > 0f)
		{
			num2 = Mathf.Pow(num2, 1.3f);
			int num4 = (int)((double)(num2 * (float)(stay ? 15 : 240)) + 0.999);
			if (num4 > (stay ? 6 : 99))
			{
				SkillTargetLocal target = new SkillTargetLocal
				{
					id = reference.id,
					type = ETargetType.Vegetable
				};
				SkillTargetLocal caster = new SkillTargetLocal
				{
					id = 1,
					type = ETargetType.Player
				};
				gameData.spaceSector.skillSystem.DamageGroundObjectByLocalCaster(localLoadedPlanetFactory, num4, 1, ref target, ref caster);
			}
		}
	}
}
