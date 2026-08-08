using System;
using System.Collections.Generic;
using System.Linq;
using NGPT;
using PowerNetworkStructures;
using UnityEngine;

public class BuildTool_BlueprintPaste : BuildTool
{
	public BlueprintData blueprint;

	public string blueprintPath = "";

	public bool castTerrain;

	public bool castPlatform;

	public bool castGround;

	public Vector3 castGroundPos = Vector3.zero;

	public Vector3 castGroundPosSnapped = Vector3.zero;

	public bool isDragging;

	public Vector3 startGroundPosSnapped = Vector3.zero;

	public Vector3 lastGroundPosSnapped = Vector3.zero;

	public Vector3[] dotsSnapped;

	public int dotsCursor;

	public BPGratBox dragArcBox = BPGratBox.zero;

	public bool cursorValid;

	public Vector3 cursorTarget;

	public bool openFromCopy;

	public EBlueprintPasteResult result;

	public int gratBoxCursor;

	public BPGratBox[] bpGratBoxArr;

	public IntVector4[] bpGratBoxConditionArr;

	public Dictionary<int, uint> highlightItems;

	public bool reformPartialPaste;

	public bool reformFillOnly;

	public bool saveReform = true;

	public bool quickPaste = true;

	public bool useReforms = true;

	public bool usePalette;

	public bool autoBuryBase;

	public bool hasPastedReform;

	public bool skipAutoReform;

	public byte[] previewReform;

	public BuildPreview[] bpPool;

	public AnimData[] animPool;

	public ComputeBuffer animBuffer;

	public SignData[] signPool;

	public ComputeBuffer bpSignBuffer;

	public Material bpSignMat;

	public ComputeBuffer previewReformBuffer;

	public uint[] previewReformColors;

	public ComputeBuffer previewReformColorBuffer;

	public int bpCursor;

	public bool onlyShowErrorModel;

	public bool hideErrorModel;

	public int gratAreaCount;

	public float yaw;

	public int anchorType;

	public GameObject anchorObj;

	private Pose[] belt_slots = new Pose[4]
	{
		new Pose(new Vector3(0f, 0f, 0f), Quaternion.identity),
		new Pose(new Vector3(0f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f)),
		new Pose(new Vector3(0f, 0f, 0f), Quaternion.Euler(0f, 180f, 0f)),
		new Pose(new Vector3(0f, 0f, 0f), Quaternion.Euler(0f, -90f, 0f))
	};

	private const float Pi = MathF.PI;

	private const float HalfPi = MathF.PI / 2f;

	private const float DoublePi = MathF.PI * 2f;

	private UIBlueprintInspector uiInspector;

	private UIBpPasteTipController uiTipController;

	private UIBpPasteFunctionPanel uiPasteFunctionPanel;

	private bool drag_box_size_changed;

	private IntVector2 drag_box_size = IntVector2.one;

	private int grag_box_tab = 2;

	private bool _gratbox_contain_pole;

	private Dictionary<long, int> _tmp_pos_bpidx_dic;

	private Dictionary<long, int> _tmp_pos_bpidx_dic2;

	private bool notArrangeOverlapBP;

	private int[] bpIdWitchWillRebuildCoverBelt;

	private int bpIdWitchWillRebuildCoverBeltCursor;

	public string stageMessage = "";

	public List<EBuildCondition> _tmp_error_types;

	public ulong[] _tmpErrorBuildings;

	public const float kBuildingPosPrecision = 16f;

	public int _tmpErrorTipsCursor;

	public Dictionary<uint, uint> errorGrid;

	public Dictionary<uint, HashSet<EBuildCondition>> rootGridErrors;

	public Dictionary<uint, Vector4> rootGridCenter;

	private const int maxErrorMessageCnt = 8;

	private Dictionary<int, int> tmpModLevel;

	private Dictionary<int, int> testModLevel;

	private HashSet<int> reformGridIds;

	private Vector3[] reformPositions;

	private int reformPosCursor;

	private const int kFoundationItemId = 1131;

	private const byte kUndecalReformData = 224;

	private const byte kBannedReformData = byte.MaxValue;

	private const byte kSkipReformData = 254;

	private const byte kMaxVaildReformData = 254;

	private int[] tmp_entity_ids;

	private byte[] tmp_reform_color_index;

	private Dictionary<int, byte> tmpRemovedDFGBaseRuinIds;

	private int[] tmpReformIncTable;

	private const int WATER_PUMP_ITEMID = 2306;

	private int latitudeCount;

	public int estNeedSandCount;

	public int estReformCount;

	private const int kLngStep = 4;

	private const int kLatStep = 2;

	private const int kRemoveBaseNeedSand = 100000;

	private const int kSandPointPerCount = 3;

	public bool isAreaValid
	{
		get
		{
			for (int i = 0; i < gratBoxCursor; i++)
			{
				if (bpGratBoxConditionArr[i].x > 0 || bpGratBoxConditionArr[i].y > 0 || bpGratBoxConditionArr[i].z > 0 || bpGratBoxConditionArr[i].w > 0)
				{
					return false;
				}
			}
			return true;
		}
	}

	public int segment
	{
		get
		{
			if (planet.aux.activeGrid != null)
			{
				return planet.aux.activeGrid.segment;
			}
			return 200;
		}
	}

	public bool bMeetTech
	{
		get
		{
			if (BlueprintData.IsNullOrEmpty(blueprint))
			{
				return false;
			}
			if (base.actionBuild == null || base.actionBuild.history == null)
			{
				return false;
			}
			if (base.actionBuild.history.blueprintLimit >= blueprint.buildings.Length)
			{
				return base.actionBuild.history.bpReformLimit >= blueprint.reformData.reformCount;
			}
			return false;
		}
	}

	public bool showNormalTip
	{
		get
		{
			if (_tmp_error_types == null || _tmp_error_types.Count == 0)
			{
				return _tmpErrorTipsCursor == 0;
			}
			return false;
		}
	}

	public bool cannotBuild
	{
		get
		{
			if (_tmp_error_types == null || _tmp_error_types.Count <= 0)
			{
				return _tmpErrorTipsCursor > 0;
			}
			return true;
		}
	}

	protected override void _OnInit()
	{
		dotsSnapped = new Vector3[15];
		dotsCursor = 0;
		gratBoxCursor = 0;
		bpGratBoxArr = new BPGratBox[64];
		bpGratBoxConditionArr = new IntVector4[64];
		uiInspector = UIRoot.instance.uiGame.blueprintPasteInspector;
		uiTipController = UIRoot.instance.uiGame.bpPasteTipController;
		uiPasteFunctionPanel = UIRoot.instance.uiGame.bpPasteFunctionPanel;
		anchorObj = UnityEngine.Object.Instantiate(Configs.builtin.blueprintAnchor, uiInspector.gridGizmoTrans);
		MainCamera.onPostRender += OnCameraPostRender;
	}

	protected override void _OnFree()
	{
		dotsSnapped = null;
		dotsCursor = 0;
		FreeBuildPreviews();
		UnityEngine.Object.Destroy(anchorObj);
		MainCamera.onPostRender -= OnCameraPostRender;
	}

	protected override void _OnOpen()
	{
		castTerrain = false;
		castPlatform = false;
		castGround = false;
		castGroundPos = Vector3.zero;
		startGroundPosSnapped = (lastGroundPosSnapped = (castGroundPosSnapped = Vector3.zero));
		dragArcBox = BPGratBox.zero;
		cursorValid = false;
		cursorTarget = Vector3.zero;
		isDragging = false;
		yaw = 0f;
		dotsCursor = 0;
		anchorType = 0;
		if (anchorObj != null && anchorObj.gameObject != null)
		{
			anchorObj.gameObject.SetActive(value: true);
		}
		if (highlightItems == null)
		{
			highlightItems = new Dictionary<int, uint>();
		}
		if (reformGridIds == null)
		{
			reformGridIds = new HashSet<int>();
		}
		if (tmpModLevel == null)
		{
			tmpModLevel = new Dictionary<int, int>();
		}
		ResetBuildPreviews();
		base.buildPreviews.Clear();
		RefreshBlueprintUI();
		RefreshPreviewReformColor();
	}

	protected override void _OnClose()
	{
		if (base.actionBuild.blueprintMode == EBlueprintMode.Paste)
		{
			base.actionBuild.blueprintMode = EBlueprintMode.None;
		}
		yaw = 0f;
		dotsCursor = 0;
		anchorType = 0;
		if (anchorObj != null && anchorObj.gameObject != null)
		{
			anchorObj.gameObject.SetActive(value: false);
		}
		startGroundPosSnapped = (lastGroundPosSnapped = (castGroundPosSnapped = Vector3.zero));
		dragArcBox = BPGratBox.zero;
		if (highlightItems != null)
		{
			highlightItems.Clear();
		}
		if (reformGridIds != null)
		{
			reformGridIds.Clear();
		}
		if (tmpModLevel != null)
		{
			tmpModLevel.Clear();
		}
		ResetStatesOnClose();
		openFromCopy = false;
		uiInspector._Close();
		uiTipController._Close();
		uiPasteFunctionPanel._Close();
		blueprint = null;
		blueprintPath = "";
	}

	protected override void _OnTick(long time)
	{
		if (BlueprintData.IsNullOrEmpty(blueprint) || (blueprint.buildings.Length == 0 && !useReforms))
		{
			base.actionBuild.Close();
			_Close();
			return;
		}
		ClearErrorMessage();
		UpdateRaycast();
		CheckBuildConditionsPrestage();
		if (base.controller.cmd.stage == 0)
		{
			OperatingPrestage();
		}
		else if (base.controller.cmd.stage == 1)
		{
			Operating();
		}
		UpdatePreviewModels(base.actionBuild.model);
		TranslateErrorType();
	}

	public override bool DetermineActive()
	{
		if (planet != null && planet.gasItems != null && planet.gasItems.Length != 0)
		{
			base.actionBuild.blueprintMode = EBlueprintMode.None;
		}
		if (blueprint != null && base.actionBuild.blueprintMode == EBlueprintMode.Paste)
		{
			return base.controller.cmd.mode == 0;
		}
		return false;
	}

	public void RefreshBlueprintUI()
	{
		uiInspector.SetBlueprint(blueprint, blueprintPath);
		uiInspector._Open();
		uiTipController._Open();
		uiPasteFunctionPanel._Open();
	}

	public void UpdateRaycast()
	{
		castTerrain = false;
		castPlatform = false;
		castGround = false;
		castGroundPos = Vector3.zero;
		castGroundPosSnapped = Vector3.zero;
		cursorValid = false;
		cursorTarget = Vector3.zero;
		if (!VFInput.onGUI && VFInput.inScreen)
		{
			int layerMask = 8720;
			castGround = Physics.Raycast(mouseRay, out var hitInfo, 800f, layerMask, QueryTriggerInteraction.Collide);
			if (castGround)
			{
				Layer layer = (Layer)hitInfo.collider.gameObject.layer;
				castTerrain = layer == Layer.Terrain || layer == Layer.Water;
				castPlatform = layer == Layer.Platform;
				castGroundPos = (base.controller.cmd.test = (base.controller.cmd.target = hitInfo.point));
				castGroundPosSnapped = base.actionBuild.planetAux.Snap(castGroundPos, castTerrain);
				if (isDragging)
				{
					castGroundPosSnapped = castGroundPosSnapped.normalized * startGroundPosSnapped.magnitude;
				}
				base.controller.cmd.test = castGroundPosSnapped;
				Vector3 normalized = castGroundPosSnapped.normalized;
				if (Physics.Raycast(new Ray(castGroundPosSnapped + normalized * 10f, -normalized), out hitInfo, 20f, 8720, QueryTriggerInteraction.Collide))
				{
					base.controller.cmd.test = hitInfo.point;
				}
				cursorTarget = castGroundPosSnapped;
				cursorValid = true;
			}
		}
		base.controller.cmd.state = (cursorValid ? 1 : 0);
		base.controller.cmd.target = (cursorValid ? cursorTarget : Vector3.zero);
	}

	public void LiftBuildings(int deltaHeight)
	{
		bool flag = true;
		float num = float.MaxValue;
		float num2 = float.MinValue;
		for (int i = 0; i < blueprint.buildings.Length; i++)
		{
			BlueprintBuilding blueprintBuilding = blueprint.buildings[i];
			PrefabDesc prefabDesc = LDB.models.Select(blueprintBuilding.modelIndex).prefabDesc;
			if (prefabDesc.isBelt || prefabDesc.isInserter || prefabDesc.isMonitor || prefabDesc.isSpraycoster)
			{
				if (blueprintBuilding.localOffset_z <= blueprintBuilding.localOffset_z2)
				{
					if (num > blueprintBuilding.localOffset_z)
					{
						num = blueprintBuilding.localOffset_z;
					}
					if (num2 < blueprintBuilding.localOffset_z2)
					{
						num2 = blueprintBuilding.localOffset_z2;
					}
				}
				else
				{
					if (num > blueprintBuilding.localOffset_z2)
					{
						num = blueprintBuilding.localOffset_z2;
					}
					if (num2 < blueprintBuilding.localOffset_z)
					{
						num2 = blueprintBuilding.localOffset_z;
					}
				}
				continue;
			}
			flag = false;
			break;
		}
		if (flag && num + (float)deltaHeight > -0.1f && num2 + (float)deltaHeight < 48.1f)
		{
			for (int j = 0; j < bpCursor; j++)
			{
				BlueprintBuilding obj = blueprint.buildings[j];
				obj.localOffset_z += deltaHeight;
				obj.localOffset_z2 += deltaHeight;
			}
		}
	}

	public void OperatingPrestage()
	{
		base.controller.cmd.stage = 0;
		if (isDragging)
		{
			bool flag = DeterminRotate();
			bool flag2 = DeterminAnchorType();
			if (DetermineDragDots(flag) || flag2 || flag)
			{
				ClearReformData();
				bool flag3 = CheckBuildConditionsPrestage();
				GenerateBlueprintGratBoxes();
				bool flag4 = CheckBuildConditionsPrestage();
				DeterminePreviewsPrestage(flag || (!flag3 && flag4));
			}
			bool flag5 = false;
			flag5 = CheckBuildConditionsPrestage();
			if (!VFInput.blueprintPasteOperate0.onUp)
			{
				return;
			}
			if (flag5)
			{
				base.controller.cmd.stage = 1;
				GenerateBlueprintGratBoxes();
				DeterminePreviewsPrestage(_forceRefreshBP: true);
				ActiveColliders(base.actionBuild.model);
				flag5 = CheckBuildConditions();
				DeterminePreviews();
				result = (flag5 ? (result & ~EBlueprintPasteResult.HasError) : (result | EBlueprintPasteResult.HasError));
				DeactiveColliders(base.actionBuild.model);
				CalculateReformData();
				if (flag5 && quickPaste && (result & EBlueprintPasteResult.HasReform) == 0)
				{
					CreatePrebuilds();
					ResetStates();
				}
			}
			isDragging = false;
			startGroundPosSnapped = castGroundPosSnapped;
			ErrorGridClustering();
			return;
		}
		bool flag6 = false;
		if (cursorValid)
		{
			bool flag7 = DeterminRotate();
			bool flag8 = DeterminAnchorType();
			bool flag9 = flag7;
			flag9 = flag9 || flag8;
			if (VFInput._liftBeltsHeight)
			{
				if (VFInput._notSnapBuild)
				{
					LiftBuildings(5);
				}
				else
				{
					LiftBuildings(1);
				}
				flag9 = true;
			}
			else if (VFInput._reduceBeltsHeight)
			{
				if (VFInput._notSnapBuild)
				{
					LiftBuildings(-5);
				}
				else
				{
					LiftBuildings(-1);
				}
				flag9 = true;
			}
			Vector3 vector = dotsSnapped[0];
			dotsSnapped[0] = BlueprintUtils.RecalculateCursorPos(castGroundPosSnapped, yaw, blueprint, anchorType, segment);
			dotsCursor = 1;
			BlueprintUtils.SnapTropic(base.actionBuild, blueprint, dotsSnapped, dotsCursor, yaw, segment);
			if (flag9 | ((vector - dotsSnapped[0]).sqrMagnitude > 0.01f))
			{
				ClearReformData();
				bool flag10 = CheckBuildConditionsPrestage();
				GenerateBlueprintGratBoxes();
				bool flag11 = CheckBuildConditionsPrestage();
				DeterminePreviewsPrestage(flag7 || (!flag10 && flag11));
			}
			flag6 = CheckBuildConditionsPrestage();
			if (VFInput.blueprintPasteOperate0.onDown && flag6)
			{
				isDragging = true;
				grag_box_tab = 2;
				drag_box_size_changed = false;
				InitArcGratBox();
				GenerateBlueprintGratBoxes();
				DeterminePreviewsPrestage(flag7);
			}
		}
		else
		{
			bool num = (castGroundPosSnapped - startGroundPosSnapped).sqrMagnitude > 0.01f;
			dotsCursor = 0;
			if (num)
			{
				ClearReformData();
				GenerateBlueprintGratBoxes();
				DeterminePreviewsPrestage();
			}
			flag6 = false;
		}
		if (!isDragging)
		{
			startGroundPosSnapped = lastGroundPosSnapped;
			lastGroundPosSnapped = castGroundPosSnapped;
		}
	}

	private void InitArcGratBox()
	{
		startGroundPosSnapped = lastGroundPosSnapped;
		BlueprintUtils.GetMinimumGratBox(BlueprintUtils.RecalculateCursorPos(startGroundPosSnapped, yaw, blueprint, anchorType, segment).normalized, ref dragArcBox);
		DetermineDragDots(_hasRotate: false);
		lastGroundPosSnapped = castGroundPosSnapped;
	}

	public void ResetDragboxSize(bool _resetYaw = false, bool _resetAnchorType = false)
	{
		if (_resetYaw)
		{
			yaw = 0f;
		}
		if (_resetAnchorType)
		{
			anchorType = 0;
		}
		int num = Mathf.FloorToInt(yaw / 89.9f);
		if (num == 0 || num == 2)
		{
			drag_box_size = new IntVector2(blueprint.dragBoxSize_x, blueprint.dragBoxSize_y);
		}
		else
		{
			drag_box_size = new IntVector2(blueprint.dragBoxSize_y, blueprint.dragBoxSize_x);
		}
	}

	public bool DetermineDragDots(bool _hasRotate)
	{
		bool flag = (castGroundPosSnapped - lastGroundPosSnapped).sqrMagnitude > 0.01f;
		drag_box_size_changed = false;
		if (_hasRotate)
		{
			ResetDragboxSize();
		}
		if (cursorValid)
		{
			Vector3 begin = BlueprintUtils.RecalculateCursorPos(startGroundPosSnapped, yaw, blueprint, anchorType, segment);
			Vector3 end = BlueprintUtils.RecalculateCursorPos(castGroundPosSnapped, yaw, blueprint, anchorType, segment);
			Vector3 vector = BlueprintUtils.RecalculateCursorPos(lastGroundPosSnapped, yaw, blueprint, anchorType, segment);
			float longitudeRad = BlueprintUtils.GetLongitudeRad(end.normalized);
			float longitudeRad2 = BlueprintUtils.GetLongitudeRad(vector.normalized);
			float latitudeRad = BlueprintUtils.GetLatitudeRad(end.normalized);
			float num = ((latitudeRad >= 1.5707864f || latitudeRad <= -1.5707864f) ? 0f : (longitudeRad - longitudeRad2));
			num = Mathf.Repeat(num + MathF.PI, MathF.PI * 2f) - MathF.PI;
			dragArcBox.endLongitudeRad += num;
			dragArcBox.endLatitudeRad = latitudeRad;
			BPGratBox gratBox = dragArcBox;
			gratBox.x = ((dragArcBox.x < dragArcBox.z) ? dragArcBox.x : dragArcBox.z);
			gratBox.z = ((dragArcBox.x > dragArcBox.z) ? dragArcBox.x : dragArcBox.z);
			if (dragArcBox.x < dragArcBox.z)
			{
				if (gratBox.z > gratBox.x + MathF.PI * 2f - 1E-05f - 4E-06f)
				{
					gratBox.z = gratBox.x + MathF.PI * 2f - 1E-05f - 4E-06f;
				}
				gratBox.z = Mathf.Repeat(gratBox.z + MathF.PI, MathF.PI * 2f) - MathF.PI;
			}
			else
			{
				if (gratBox.x < gratBox.z - MathF.PI * 2f + 1E-05f + 4E-06f)
				{
					gratBox.x = gratBox.z - MathF.PI * 2f + 1E-05f + 4E-06f;
				}
				gratBox.x = Mathf.Repeat(gratBox.x + MathF.PI, MathF.PI * 2f) - MathF.PI;
			}
			gratBox.y = ((dragArcBox.y < dragArcBox.w) ? dragArcBox.y : dragArcBox.w);
			gratBox.w = ((dragArcBox.y > dragArcBox.w) ? dragArcBox.y : dragArcBox.w);
			if (VFInput._cursorMinusKey.onDown)
			{
				grag_box_tab = 2;
				drag_box_size.x = ((drag_box_size.x - 1 < 1) ? 1 : (drag_box_size.x - 1));
				drag_box_size.y = ((drag_box_size.y - 1 < 1) ? 1 : (drag_box_size.y - 1));
				flag = true;
				drag_box_size_changed = true;
			}
			if (VFInput._cursorPlusKey.onDown)
			{
				grag_box_tab = 2;
				drag_box_size.x = ((drag_box_size.x + 1 > Math.Max(blueprint.dragBoxSize_x * 2, 40)) ? drag_box_size.x : (drag_box_size.x + 1));
				drag_box_size.y = ((drag_box_size.y + 1 > Math.Max(blueprint.dragBoxSize_y * 2, 40)) ? drag_box_size.y : (drag_box_size.y + 1));
				flag = true;
				drag_box_size_changed = true;
			}
			if (VFInput._switchModelStyle.onDown)
			{
				grag_box_tab++;
				int num2 = Mathf.RoundToInt(Mathf.PingPong(grag_box_tab, 6f)) - 3;
				drag_box_size.x = blueprint.dragBoxSize_x + num2;
				drag_box_size.y = blueprint.dragBoxSize_y + num2;
				drag_box_size.x = ((drag_box_size.x < 1) ? 1 : drag_box_size.x);
				drag_box_size.y = ((drag_box_size.y < 1) ? 1 : drag_box_size.y);
				flag = true;
				drag_box_size_changed = true;
			}
			int num3 = dotsCursor;
			Vector3 lhs = Vector3.zero;
			if (num3 > 1)
			{
				lhs = dotsSnapped[1] - dotsSnapped[0];
			}
			dotsCursor = planet.aux.SnapDotsByGratBoxNonAlloc(begin, end, gratBox, drag_box_size, blueprint.areas.Length > 1, yaw, 0, dotsSnapped);
			if (dotsCursor == num3 && !drag_box_size_changed && (num3 == 1 || Vector3.Dot(lhs, dotsSnapped[1] - dotsSnapped[0]) > lhs.sqrMagnitude / 2f))
			{
				flag = false;
			}
			if (blueprint.areas.Length > 1)
			{
				dotsCursor = 1;
			}
			BlueprintUtils.SnapTropic(base.actionBuild, blueprint, dotsSnapped, dotsCursor, yaw, segment);
			lastGroundPosSnapped = castGroundPosSnapped;
		}
		return flag;
	}

	public bool DeterminRotate()
	{
		if ((blueprint.areas.Length % 2 != 1 || blueprint.areas.Length / 2 != blueprint.primaryAreaIdx) && blueprint.areas.Length > 1)
		{
			bool flag = blueprint.primaryAreaIdx < blueprint.areas.Length / 2;
			if (BlueprintUtils.GetLatitudeRad(castGroundPosSnapped.normalized) > 0f != flag)
			{
				yaw = 180f;
			}
			else
			{
				yaw = 0f;
			}
		}
		else
		{
			if (VFInput._rotate.onDown)
			{
				yaw += ((blueprint.areas.Length > 1) ? 180 : 270);
				yaw %= 360f;
				return true;
			}
			if (VFInput._counterRotate.onDown)
			{
				yaw -= ((blueprint.areas.Length > 1) ? 180 : 270);
				yaw = Mathf.Repeat(yaw, 360f);
				return true;
			}
		}
		return false;
	}

	public bool DeterminAnchorType()
	{
		if (isDragging)
		{
			return false;
		}
		if (VFInput._switchModelStyle.onDown)
		{
			if (blueprint.areas.Length > 1)
			{
				anchorType++;
				anchorType %= 3;
			}
			else if (blueprint.areas[0].height == 1 || blueprint.areas[0].width == 1)
			{
				if (anchorType == 0)
				{
					anchorType = 2;
				}
				else if (anchorType == 2)
				{
					anchorType = 3;
				}
				else if (anchorType == 3)
				{
					anchorType = 0;
				}
			}
			else
			{
				anchorType++;
				anchorType %= 5;
			}
			return true;
		}
		return false;
	}

	public Vector3 GetAnchorPosition()
	{
		return BlueprintUtils.RecoverOldCursorPos(dotsSnapped[0], yaw, blueprint, anchorType, segment);
	}

	public void GenerateBlueprintGratBoxes()
	{
		if (cursorValid)
		{
			_gratbox_contain_pole = false;
			if (gratBoxCursor == 1)
			{
				_gratbox_contain_pole = bpGratBoxArr[0].y > 1.5702964f || bpGratBoxArr[0].y < -1.5702964f || bpGratBoxArr[0].w > 1.5702964f || bpGratBoxArr[0].w < -1.5702964f;
			}
			gratBoxCursor = BlueprintUtils.GenerateAreaGratBoxByBPData(blueprint, bpGratBoxArr, bpGratBoxConditionArr, dotsSnapped, dotsCursor, yaw, segment);
			float extend_lng_grid = Math.Max(3.5f - (float)blueprint.dragBoxSize_x, 1.5f);
			float extend_lat_grid = Math.Max(3.5f - (float)blueprint.dragBoxSize_y, 1.5f);
			for (int i = 0; i < gratBoxCursor; i++)
			{
				bpGratBoxArr[i] = BlueprintUtils.GetExtendedGratBox(bpGratBoxArr[i], extend_lng_grid, extend_lat_grid);
			}
			Vector3 anchorPosition = GetAnchorPosition();
			if (anchorPosition.sqrMagnitude > 0.01f)
			{
				float num = factory.gameData.localPlanet.data.QueryModifiedHeight(GetAnchorPosition()) + 0.22f;
				num = ((num < 200.22f) ? 200.22f : num);
				anchorObj.transform.position = anchorPosition.normalized * num;
				anchorObj.transform.forward = anchorObj.transform.position.normalized;
			}
		}
	}

	private long hash_one(Vector3 pos)
	{
		VectorLF3 vectorLF = pos;
		vectorLF.x += 0.10123456789101112;
		vectorLF.y += 0.11234567891011121;
		vectorLF.z += 0.12345678910111212;
		int num = fast_round(vectorLF.x / 0.200001234567891);
		int num2 = fast_round(vectorLF.y / 0.200001234567891);
		int num3 = fast_round(vectorLF.z / 0.200001234567891);
		int num4 = num + 1048576;
		num2 += 1048576;
		num3 += 1048576;
		int num5 = num4 & 0x1FFFFF;
		num2 &= 0x1FFFFF;
		num3 &= 0x1FFFFF;
		return ((long)num5 << 42) | ((long)num2 << 21) | num3;
	}

	private long hash_two(Vector3 pos)
	{
		VectorLF3 vectorLF = pos;
		vectorLF.x += 0.013579111315171921;
		vectorLF.y += 0.01987654321234568;
		vectorLF.z += 0.012357111317192328;
		int num = fast_round(vectorLF.x / 0.200001234567891);
		int num2 = fast_round(vectorLF.y / 0.200001234567891);
		int num3 = fast_round(vectorLF.z / 0.200001234567891);
		int num4 = num + 1048576;
		num2 += 1048576;
		num3 += 1048576;
		int num5 = num4 & 0x1FFFFF;
		num2 &= 0x1FFFFF;
		num3 &= 0x1FFFFF;
		return ((long)num5 << 42) | ((long)num2 << 21) | num3;
	}

	private int fast_round(double x)
	{
		return (int)((x > 0.0) ? (x + 0.5) : (x - 0.5));
	}

	public void ArrangeOverlapBP()
	{
		if (_tmp_pos_bpidx_dic == null)
		{
			_tmp_pos_bpidx_dic = new Dictionary<long, int>();
		}
		_tmp_pos_bpidx_dic.Clear();
		if (_tmp_pos_bpidx_dic2 == null)
		{
			_tmp_pos_bpidx_dic2 = new Dictionary<long, int>();
		}
		_tmp_pos_bpidx_dic2.Clear();
		for (int i = 0; i < bpCursor; i++)
		{
			BuildPreview buildPreview = bpPool[i];
			if (buildPreview.desc.isBelt && buildPreview.output != null && buildPreview.output.desc.isBelt)
			{
				buildPreview.output.input = buildPreview;
			}
		}
		for (int j = 0; j < bpCursor; j++)
		{
			BuildPreview buildPreview2 = bpPool[j];
			Vector3 vector = (buildPreview2.desc.isInserter ? (buildPreview2.lpos * (71f / 81f) + buildPreview2.lpos2 * 1.4234567f) : buildPreview2.lpos);
			long key = hash_one(vector);
			long key2 = hash_two(vector);
			bool num = _tmp_pos_bpidx_dic.ContainsKey(key);
			bool flag = _tmp_pos_bpidx_dic2.ContainsKey(key2);
			BuildPreview buildPreview3 = (num ? bpPool[_tmp_pos_bpidx_dic[key]] : null);
			BuildPreview buildPreview4 = (flag ? bpPool[_tmp_pos_bpidx_dic2[key2]] : null);
			if (num)
			{
				if (buildPreview2.desc == buildPreview3.desc)
				{
					_tmp_pos_bpidx_dic[key] = j;
					if (buildPreview2.desc.isBelt)
					{
						if (buildPreview2.input != null && buildPreview2.output != null)
						{
							vector = 0.7f * vector + 0.15f * (buildPreview2.input.lpos + buildPreview2.output.lpos);
						}
						Vector3 vector2 = ((buildPreview3.input == null || buildPreview3.output == null) ? buildPreview3.lpos : (0.7f * buildPreview3.lpos + 0.15f * (buildPreview3.input.lpos + buildPreview3.output.lpos)));
						if ((vector2 - vector).sqrMagnitude < 0.25f)
						{
							buildPreview2.coverbp = buildPreview3;
							buildPreview3.bpgpuiModelId = -1;
							buildPreview3.condition = EBuildCondition.BlueprintBPOverlap;
						}
					}
					else
					{
						buildPreview2.coverbp = buildPreview3;
						buildPreview3.bpgpuiModelId = -1;
						buildPreview3.condition = EBuildCondition.BlueprintBPOverlap;
					}
				}
			}
			else
			{
				_tmp_pos_bpidx_dic[key] = j;
			}
			if (flag)
			{
				if (buildPreview2.desc != buildPreview4.desc)
				{
					continue;
				}
				_tmp_pos_bpidx_dic2[key2] = j;
				if (buildPreview2.desc.isBelt)
				{
					if (buildPreview2.input != null && buildPreview2.output != null)
					{
						vector = 0.7f * vector + 0.15f * (buildPreview2.input.lpos + buildPreview2.output.lpos);
					}
					Vector3 vector3 = ((buildPreview4.input == null || buildPreview4.output == null) ? buildPreview4.lpos : (0.7f * buildPreview4.lpos + 0.15f * (buildPreview4.input.lpos + buildPreview4.output.lpos)));
					if ((vector3 - vector).sqrMagnitude < 0.25f)
					{
						buildPreview2.coverbp = buildPreview4;
						buildPreview4.bpgpuiModelId = -1;
						buildPreview4.condition = EBuildCondition.BlueprintBPOverlap;
					}
				}
				else
				{
					buildPreview2.coverbp = buildPreview4;
					buildPreview4.bpgpuiModelId = -1;
					buildPreview4.condition = EBuildCondition.BlueprintBPOverlap;
				}
			}
			else
			{
				_tmp_pos_bpidx_dic2[key2] = j;
			}
		}
		for (int k = 0; k < bpCursor; k++)
		{
			BuildPreview buildPreview5 = bpPool[k];
			if (buildPreview5.desc.isBelt && buildPreview5.input != null && buildPreview5.input.desc.isBelt)
			{
				buildPreview5.input = null;
			}
		}
		for (int l = 0; l < bpCursor; l++)
		{
			BuildPreview buildPreview6 = bpPool[l];
			if (buildPreview6.condition == EBuildCondition.BlueprintBPOverlap)
			{
				continue;
			}
			BuildPreview buildPreview7 = ((buildPreview6.coverbp == null) ? buildPreview6 : buildPreview6.coverbp);
			while (true)
			{
				if ((buildPreview6.output == null && buildPreview7.output != null) || (buildPreview6.output != null && buildPreview6.output.condition == EBuildCondition.BlueprintBPOverlap))
				{
					Vector3 pos = ((buildPreview7.output == null) ? (buildPreview6.output.desc.isInserter ? (buildPreview6.output.lpos * (71f / 81f) + buildPreview6.output.lpos2 * 1.4234567f) : buildPreview6.output.lpos) : (buildPreview7.output.desc.isInserter ? (buildPreview7.output.lpos * (71f / 81f) + buildPreview7.output.lpos2 * 1.4234567f) : buildPreview7.output.lpos));
					long key3 = hash_one(pos);
					long key4 = hash_two(pos);
					bool num2 = _tmp_pos_bpidx_dic.ContainsKey(key3);
					bool flag2 = _tmp_pos_bpidx_dic2.ContainsKey(key4);
					BuildPreview buildPreview8 = (num2 ? bpPool[_tmp_pos_bpidx_dic[key3]] : null);
					BuildPreview buildPreview9 = (flag2 ? bpPool[_tmp_pos_bpidx_dic2[key4]] : null);
					BuildPreview output = ((buildPreview8 != null && buildPreview8.condition != EBuildCondition.BlueprintBPOverlap) ? buildPreview8 : buildPreview9);
					buildPreview6.output = output;
					buildPreview6.outputFromSlot = ((buildPreview7.output != null) ? buildPreview7.outputFromSlot : buildPreview6.outputFromSlot);
					buildPreview6.outputToSlot = ((buildPreview7.output != null) ? buildPreview7.outputToSlot : buildPreview6.outputToSlot);
					if (buildPreview6.desc.isBelt && buildPreview7.output != null && (buildPreview6.parameters == null || buildPreview6.paramCount == 0) && buildPreview7.parameters != null && buildPreview7.paramCount > 0)
					{
						buildPreview6.SetParameters(buildPreview7.paramCount, buildPreview7.parameters);
					}
				}
				if ((buildPreview6.input == null && buildPreview7.input != null) || (buildPreview6.input != null && buildPreview6.input.condition == EBuildCondition.BlueprintBPOverlap))
				{
					Vector3 pos2 = ((buildPreview7.input == null) ? (buildPreview6.input.desc.isInserter ? (buildPreview6.input.lpos * (71f / 81f) + buildPreview6.input.lpos2 * 1.4234567f) : buildPreview6.input.lpos) : (buildPreview7.input.desc.isInserter ? (buildPreview7.input.lpos * (71f / 81f) + buildPreview7.input.lpos2 * 1.4234567f) : buildPreview7.input.lpos));
					long key5 = hash_one(pos2);
					long key6 = hash_two(pos2);
					bool num3 = _tmp_pos_bpidx_dic.ContainsKey(key5);
					bool flag3 = _tmp_pos_bpidx_dic2.ContainsKey(key6);
					BuildPreview buildPreview10 = (num3 ? bpPool[_tmp_pos_bpidx_dic[key5]] : null);
					BuildPreview buildPreview11 = (flag3 ? bpPool[_tmp_pos_bpidx_dic2[key6]] : null);
					BuildPreview input = ((buildPreview10 != null && buildPreview10.condition != EBuildCondition.BlueprintBPOverlap) ? buildPreview10 : buildPreview11);
					buildPreview6.input = input;
					buildPreview6.inputToSlot = ((buildPreview7.input != null) ? buildPreview7.inputToSlot : buildPreview6.inputToSlot);
					buildPreview6.inputFromSlot = ((buildPreview7.input != null) ? buildPreview7.inputFromSlot : buildPreview6.inputFromSlot);
					if (buildPreview6.desc.isBelt && buildPreview7.input != null && (buildPreview6.parameters == null || buildPreview6.paramCount == 0) && buildPreview7.parameters != null && buildPreview7.paramCount > 0)
					{
						buildPreview6.SetParameters(buildPreview7.paramCount, buildPreview7.parameters);
					}
				}
				if (buildPreview7.coverbp == null)
				{
					break;
				}
				buildPreview7 = buildPreview7.coverbp;
			}
		}
		_tmp_pos_bpidx_dic.Clear();
		_tmp_pos_bpidx_dic2.Clear();
	}

	public void DeterminePreviewsPrestage(bool _forceRefreshBP = false, bool retry = false)
	{
		if (!cursorValid && !retry)
		{
			return;
		}
		int num = blueprint.buildings.Length;
		int num2 = ((blueprint.areas.Length > 1) ? num : (num * dotsCursor));
		int num3 = 0;
		for (int i = 0; i < bpCursor; i++)
		{
			num3 += bpPool[i].bpgpuiModelId;
		}
		if (bpPool == null || num3 != num2 || bpCursor != num2 || drag_box_size_changed || _forceRefreshBP || _gratbox_contain_pole)
		{
			if (planet != null && planet.factoryLoaded && planet.factoryModel.bpgpuiManager != null)
			{
				planet.factoryModel.bpgpuiManager.Reset();
			}
			bpCursor = BlueprintUtils.InitBuildPreviewByBPData(blueprint, ref bpPool, dotsCursor);
			if (bpCursor > 0)
			{
				if (animPool == null || animPool.Length < bpCursor + 1)
				{
					_ = animPool;
					animPool = new AnimData[bpCursor + 1];
					if (animBuffer != null)
					{
						animBuffer.Release();
					}
					animBuffer = new ComputeBuffer(bpCursor + 1, 20, ComputeBufferType.Default);
				}
				if (signPool == null || signPool.Length < bpCursor)
				{
					_ = signPool;
					signPool = new SignData[bpCursor];
					if (bpSignBuffer != null)
					{
						bpSignBuffer.Release();
					}
					bpSignBuffer = new ComputeBuffer(bpCursor, 56, ComputeBufferType.Default);
				}
			}
			notArrangeOverlapBP = true;
			_gratbox_contain_pole = false;
		}
		BlueprintUtils.RefreshBuildPreview(planet, blueprint, bpPool, ref previewReform, useReforms && !hasPastedReform, dotsSnapped, dotsCursor, bpGratBoxConditionArr, yaw, autoBuryBase, segment);
		if (notArrangeOverlapBP && isAreaValid)
		{
			ArrangeOverlapBP();
			notArrangeOverlapBP = false;
		}
		for (int j = 0; j < bpCursor; j++)
		{
			BuildPreview buildPreview = bpPool[j];
			if (buildPreview.bpgpuiModelId > 0 && buildPreview.needModel)
			{
				if (buildPreview.bpgpuiModelInstIndex < 0)
				{
					AddBPGPUIModel(buildPreview);
				}
				else
				{
					AlterBPGPUIModel(buildPreview);
				}
			}
		}
		SyncAnimBuffer();
		planet.factoryModel.bpgpuiManager.animBuffer = animBuffer;
		planet.factoryModel.bpgpuiManager.SyncAllGPUBuffer();
		SyncSignBuffer();
		SyncReformBuffer();
	}

	public bool CheckBuildConditionsPrestage()
	{
		if (!bMeetTech)
		{
			if (BlueprintData.IsNullOrEmpty(blueprint) || base.actionBuild == null || base.actionBuild.history == null)
			{
				AddErrorMessage(EBuildCondition.BlueprintNeedTech);
				AddErrorMessage(EBuildCondition.BlueprintReformNeedTech);
			}
			else
			{
				if (base.actionBuild.history.blueprintLimit < blueprint.buildings.Length)
				{
					AddErrorMessage(EBuildCondition.BlueprintNeedTech);
				}
				if (base.actionBuild.history.bpReformLimit < blueprint.reformData.reformCount)
				{
					AddErrorMessage(EBuildCondition.BlueprintReformNeedTech);
				}
			}
			return false;
		}
		if (planet != null && planet.gasItems != null && planet.gasItems.Length != 0)
		{
			AddErrorMessage(EBuildCondition.Failure);
			return false;
		}
		for (int i = 0; i < gratBoxCursor; i++)
		{
			Vector4 vector = bpGratBoxConditionArr[i];
			if (vector.x > 0f)
			{
				AddErrorMessage(EBuildCondition.BlueprintAreaCrossTropic);
				return false;
			}
			if (vector.y > 0f)
			{
				AddErrorMessage(EBuildCondition.BlueprintAreaNotEnoughSpace);
				return false;
			}
			if (vector.z > 0f)
			{
				AddErrorMessage(EBuildCondition.BlueprintNotAlignTropicAnchor);
				return false;
			}
			if (vector.w > 0f)
			{
				AddErrorMessage(EBuildCondition.BlueprintWrongTropicRatio);
				return false;
			}
		}
		return true;
	}

	public void Operating()
	{
		if (VFInput._blueprintHideCorrectBuilding != onlyShowErrorModel)
		{
			onlyShowErrorModel = !onlyShowErrorModel;
			DeterminePreviews();
		}
		if (VFInput.shift != hideErrorModel)
		{
			hideErrorModel = !hideErrorModel;
			DeterminePreviews();
		}
		if (VFInput.blueprintPasteForceDown)
		{
			PasteForceDown();
		}
		if ((result & (EBlueprintPasteResult.HasReform | EBlueprintPasteResult.BuildingNeedReform)) > EBlueprintPasteResult.None)
		{
			if (VFInput._blueprintBuildFoundation)
			{
				MoveToNextStage();
			}
		}
		else if (VFInput.blueprintTryPasteDown)
		{
			MoveToNextStage();
		}
	}

	public void MoveToNextStage()
	{
		if ((result & (EBlueprintPasteResult.HasReform | EBlueprintPasteResult.BuildingNeedReform)) > EBlueprintPasteResult.None)
		{
			if (DetermineReforms())
			{
				ClearErrorMessage(force: true);
				if (bpCursor <= 0)
				{
					ResetStates();
					return;
				}
				DeterminePreviewsPrestage(_forceRefreshBP: false, retry: true);
				ActiveColliders(base.actionBuild.model);
				bool flag = CheckBuildConditions();
				DeactiveColliders(base.actionBuild.model);
				result = (flag ? (result & ~EBlueprintPasteResult.HasError) : (result | EBlueprintPasteResult.HasError));
				if (flag && quickPaste)
				{
					CreatePrebuilds();
					ResetStates();
					return;
				}
				DeterminePreviews();
				CalculateReformData();
				ErrorGridClustering();
				TranslateErrorType(force: true);
			}
			else
			{
				SyncReformBuffer();
			}
		}
		else
		{
			ClearErrorMessage(force: true);
			DeterminePreviewsPrestage(_forceRefreshBP: false, retry: true);
			ActiveColliders(base.actionBuild.model);
			bool num = CheckBuildConditions();
			DeactiveColliders(base.actionBuild.model);
			if (num)
			{
				result &= ~EBlueprintPasteResult.HasError;
				CreatePrebuilds();
				ResetStates();
			}
			else
			{
				result |= EBlueprintPasteResult.HasError;
				DeterminePreviews();
				CalculateReformData();
				ErrorGridClustering();
				TranslateErrorType(force: true);
			}
		}
	}

	public void RefreshPasteSettings()
	{
		if (base.controller.cmd.stage == 1)
		{
			ClearErrorMessage(force: true);
			DeterminePreviewsPrestage(_forceRefreshBP: false, retry: true);
			ActiveColliders(base.actionBuild.model);
			bool num = CheckBuildConditions();
			DeactiveColliders(base.actionBuild.model);
			if (num)
			{
				result &= ~EBlueprintPasteResult.HasError;
			}
			else
			{
				result |= EBlueprintPasteResult.HasError;
			}
			DeterminePreviews();
			CalculateReformData();
			ErrorGridClustering();
			TranslateErrorType(force: true);
		}
		else if (base.controller.cmd.stage == 0)
		{
			ClearErrorMessage(force: true);
			DeterminePreviewsPrestage(_forceRefreshBP: false, retry: true);
			DeterminePreviews();
		}
	}

	public void PasteForceDown()
	{
		DeterminePreviewsPrestage(_forceRefreshBP: false, retry: true);
		ActiveColliders(base.actionBuild.model);
		CheckBuildConditions();
		DeactiveColliders(base.actionBuild.model);
		CreatePrebuilds();
		ResetStates();
	}

	public void SkipCurrentStage()
	{
		if ((result & EBlueprintPasteResult.HasReform) > EBlueprintPasteResult.None)
		{
			hasPastedReform = true;
			Array.Clear(previewReform, 0, previewReform.Length);
			ClearErrorMessage(force: true);
			if (bpCursor <= 0)
			{
				ResetStates();
				return;
			}
			DeterminePreviewsPrestage(_forceRefreshBP: false, retry: true);
			ActiveColliders(base.actionBuild.model);
			bool flag = CheckBuildConditions();
			DeactiveColliders(base.actionBuild.model);
			result = (flag ? (result & ~EBlueprintPasteResult.HasError) : (result | EBlueprintPasteResult.HasError));
			DeterminePreviews();
			CalculateReformData();
			ErrorGridClustering();
			TranslateErrorType(force: true);
		}
		else if ((result & EBlueprintPasteResult.BuildingNeedReform) > EBlueprintPasteResult.None)
		{
			result &= ~EBlueprintPasteResult.BuildingNeedReform;
			skipAutoReform = true;
			estReformCount = 0;
			estNeedSandCount = 0;
		}
		else
		{
			ResetStates();
		}
	}

	public void ResetStates()
	{
		base.controller.cmd.stage = 0;
		lastGroundPosSnapped = (startGroundPosSnapped = castGroundPosSnapped);
		isDragging = false;
		result = EBlueprintPasteResult.None;
		hasPastedReform = false;
		skipAutoReform = false;
		dotsCursor = 0;
		Array.Clear(dotsSnapped, 0, dotsSnapped.Length);
		gratBoxCursor = 0;
		gratAreaCount = 0;
		Array.Clear(bpGratBoxArr, 0, bpGratBoxArr.Length);
		Array.Clear(bpGratBoxConditionArr, 0, bpGratBoxConditionArr.Length);
		ResetBuildPreviews();
		dotsSnapped[0] = BlueprintUtils.RecalculateCursorPos(castGroundPosSnapped, yaw, blueprint, anchorType, segment);
		dotsCursor = 1;
		GenerateBlueprintGratBoxes();
		DeterminePreviewsPrestage();
	}

	public void ResetStatesOnClose()
	{
		base.controller.cmd.stage = 0;
		lastGroundPosSnapped = (startGroundPosSnapped = castGroundPosSnapped);
		isDragging = false;
		dotsCursor = 0;
		Array.Clear(dotsSnapped, 0, dotsSnapped.Length);
		gratBoxCursor = 0;
		gratAreaCount = 0;
		Array.Clear(bpGratBoxArr, 0, bpGratBoxArr.Length);
		Array.Clear(bpGratBoxConditionArr, 0, bpGratBoxConditionArr.Length);
		ResetBuildPreviews();
	}

	public void DeterminePreviews()
	{
		for (int i = 0; i < bpCursor; i++)
		{
			BuildPreview buildPreview = bpPool[i];
			if (buildPreview.bpgpuiModelId > 0 && buildPreview.bpgpuiModelInstIndex >= 0 && buildPreview.needModel)
			{
				AlterBPGPUIModel(buildPreview);
			}
		}
		SyncAnimBuffer();
		planet.factoryModel.bpgpuiManager.animBuffer = animBuffer;
		planet.factoryModel.bpgpuiManager.SyncAllGPUBuffer();
		SyncSignBuffer();
		SyncReformBuffer();
	}

	public override void UpdatePreviewModels(BuildModel model)
	{
		for (int i = 0; i < bpCursor; i++)
		{
			BuildPreview buildPreview = bpPool[i];
			signPool[i].SetEmpty();
			if (buildPreview == null || buildPreview.bpgpuiModelId <= 0 || !buildPreview.desc.isBelt)
			{
				continue;
			}
			uint num = 4u;
			if (highlightItems.ContainsKey(buildPreview.item.ID) && highlightItems[buildPreview.item.ID] != 0)
			{
				num = highlightItems[buildPreview.item.ID];
			}
			if (base.controller.cmd.stage == 1 && ((buildPreview.condition != EBuildCondition.Ok && hideErrorModel) || (buildPreview.condition == EBuildCondition.Ok && onlyShowErrorModel)))
			{
				continue;
			}
			if (buildPreview.condition != EBuildCondition.Ok)
			{
				num = 0u;
			}
			model.connRenderer.AddBlueprintBeltPoint(buildPreview.lpos, buildPreview.lrot, num);
			if (buildPreview.output != null && (base.controller.cmd.stage != 1 || ((!onlyShowErrorModel || buildPreview.output.condition != EBuildCondition.Ok) && (!hideErrorModel || buildPreview.output.condition == EBuildCondition.Ok))))
			{
				uint color = num;
				if (num != 0 && buildPreview.output.condition != EBuildCondition.Ok)
				{
					color = 0u;
				}
				model.connRenderer.AddBlueprintBeltConn(buildPreview.lpos, buildPreview.output.lpos, color);
			}
			if (buildPreview.input != null)
			{
				uint color2 = num;
				if (num != 0 && buildPreview.input.condition != EBuildCondition.Ok)
				{
					color2 = 0u;
				}
				model.connRenderer.AddBlueprintBeltConn(buildPreview.input.lpos, buildPreview.lpos, color2);
			}
			if (buildPreview.parameters != null && buildPreview.parameters.Length == 2 && buildPreview.parameters[0] != 0)
			{
				signPool[i].Reset(buildPreview.lpos, buildPreview.lrot, buildPreview.desc.signHeight, buildPreview.desc.signSize);
				signPool[i].iconType = 4u;
				signPool[i].iconId0 = (uint)buildPreview.parameters[0];
				signPool[i].count0 = (uint)buildPreview.parameters[1];
			}
		}
		SyncSignBuffer();
	}

	public void ForceDetermineBP()
	{
		if (base.controller.cmd.stage == 0)
		{
			GenerateBlueprintGratBoxes();
			DeterminePreviewsPrestage(_forceRefreshBP: true);
		}
		else if (base.controller.cmd.stage == 1)
		{
			if (previewReform != null)
			{
				Array.Clear(previewReform, 0, previewReform.Length);
			}
			ClearErrorMessage(force: true);
			if (bpCursor <= 0)
			{
				ResetStates();
				return;
			}
			DeterminePreviewsPrestage(_forceRefreshBP: false, retry: true);
			ActiveColliders(base.actionBuild.model);
			bool flag = CheckBuildConditions();
			DeactiveColliders(base.actionBuild.model);
			result = (flag ? (result & ~EBlueprintPasteResult.HasError) : (result | EBlueprintPasteResult.HasError));
			DeterminePreviews();
			CalculateReformData();
			ErrorGridClustering();
			TranslateErrorType(force: true);
		}
	}

	private void MatchInserter(BuildPreview bp)
	{
		CargoTraffic cargoTraffic = factory.cargoTraffic;
		EntityData[] entityPool = factory.entityPool;
		_ = cargoTraffic.beltPool;
		bool flag = bp.output == null && bp.outputObjId == 0;
		bool flag2 = bp.input == null && bp.inputObjId == 0;
		if (flag || flag2)
		{
			do
			{
				Vector3 vector = (flag ? bp.lpos2 : bp.lpos);
				Vector3 vector2 = (flag ? bp.lpos : bp.lpos2);
				Vector3 lhs = (flag ? (bp.lpos2 - bp.lpos).normalized : (bp.lpos - bp.lpos2).normalized);
				Quaternion obj = (flag ? bp.lrot2 : bp.lrot);
				Vector3 vector3 = (flag ? bp.lrot : bp.lrot2).Forward();
				Vector3 vector4 = vector;
				Quaternion quaternion = obj;
				int num = 0;
				BuildPreview buildPreview = null;
				int num2 = 0;
				int num3 = 0;
				bool flag3 = false;
				float num4 = 99f;
				int num5 = 0;
				BuildPreview buildPreview2 = null;
				int num6 = 0;
				bool flag4 = false;
				int layerMask = 393216;
				int num7 = Physics.OverlapSphereNonAlloc(vector, 0.8f, BuildTool._tmp_cols, layerMask, QueryTriggerInteraction.Collide);
				if (num7 > 0)
				{
					for (int i = 0; i < num7; i++)
					{
						float num8 = 100f;
						int num9 = 0;
						int num10 = 0;
						bool flag5 = false;
						BuildPreview buildPreview3 = null;
						if (planet.physics.GetColliderData(BuildTool._tmp_cols[i], out var cd))
						{
							if (cd.objType == EObjectType.None || cd.objType == EObjectType.Prebuild)
							{
								num10 = 0;
								num9 = ((cd.objType == EObjectType.None) ? cd.objId : (-cd.objId));
								flag5 = ObjectIsBelt(num9);
								if (flag5)
								{
									Pose objectPose = GetObjectPose(num9);
									Pose[] array = belt_slots;
									for (int j = 0; j < array.Length; j++)
									{
										Vector3 vector5 = objectPose.position + objectPose.rotation * array[j].position;
										Vector3 rhs = objectPose.rotation * array[j].rotation * new Vector3(0f, 0f, -1f);
										float num11 = Vector3.Dot(lhs, rhs);
										float num12 = Vector3.Dot((vector5 - vector2).normalized, rhs);
										if (num11 > 0.9f && num12 > 0.8f)
										{
											num8 = (objectPose.position - vector).sqrMagnitude;
											num10 = j;
											break;
										}
									}
								}
								else
								{
									Pose objectPose2 = GetObjectPose(num9);
									Pose[] localSlots = GetLocalSlots(num9);
									for (int k = 0; k < localSlots.Length; k++)
									{
										Vector3 vector6 = objectPose2.position + objectPose2.rotation * localSlots[k].position;
										Vector3 rhs2 = objectPose2.rotation * localSlots[k].rotation * new Vector3(0f, 0f, -1f);
										float num13 = Vector3.Dot(lhs, rhs2);
										float num14 = Vector3.Dot((vector6 - vector2).normalized, rhs2);
										if (num13 > 0.9702957f && num14 > 0.9702957f)
										{
											float sqrMagnitude = (vector6 - vector).sqrMagnitude;
											if (sqrMagnitude < num8)
											{
												num8 = sqrMagnitude;
												num10 = k;
											}
										}
									}
								}
							}
						}
						else if (BuildTool._tmp_cols[i].gameObject.layer == 18)
						{
							BuildPreviewModel component = BuildTool._tmp_cols[i].gameObject.GetComponent<BuildPreviewModel>();
							if (component != null)
							{
								Pose[] slotPoses = component.buildPreview.desc.slotPoses;
								if (slotPoses != null && slotPoses.Length != 0)
								{
									Pose pose = new Pose(component.trans.localPosition, component.trans.localRotation);
									for (int l = 0; l < slotPoses.Length; l++)
									{
										Vector3 vector7 = pose.position + pose.rotation * slotPoses[l].position;
										Vector3 rhs3 = pose.rotation * slotPoses[l].rotation * new Vector3(0f, 0f, -1f);
										float num15 = Vector3.Dot(lhs, rhs3);
										float num16 = Vector3.Dot((vector7 - vector2).normalized, rhs3);
										if (num15 > 0.9702957f && num16 > 0.9702957f)
										{
											float sqrMagnitude2 = (vector7 - vector).sqrMagnitude;
											if (sqrMagnitude2 < num8)
											{
												num8 = sqrMagnitude2;
												num10 = l;
												buildPreview3 = component.buildPreview;
											}
										}
									}
								}
							}
						}
						if (num8 < num4)
						{
							num4 = num8;
							num5 = num9;
							buildPreview2 = buildPreview3;
							num6 = num10;
							flag4 = flag5;
						}
					}
				}
				if (num4 < 6f && (num5 != 0 || buildPreview2 != null))
				{
					if (flag4)
					{
						if (num5 > 0)
						{
							Pose objectPose3 = GetObjectPose(num5);
							Pose[] array2 = belt_slots;
							vector4 = objectPose3.position + objectPose3.rotation * array2[num6].position;
							quaternion = objectPose3.rotation * array2[num6].rotation;
							num = num5;
							num2 = -1;
							num3 = 0;
							flag3 = true;
							Vector3 vector8 = vector2 - vector4;
							Vector3 lhs2 = -vector8;
							int beltId = entityPool[num5].beltId;
							Assert.Positive(beltId);
							BeltComponent beltComponent = cargoTraffic.beltPool[beltId];
							Assert.Positive(beltComponent.segPathId);
							int segPathId = beltComponent.segPathId;
							CargoPath cargoPath = cargoTraffic.GetCargoPath(segPathId);
							Assert.NotNull(cargoPath);
							int num17 = beltComponent.segIndex;
							int num18 = beltComponent.segIndex + beltComponent.segLength;
							int num19 = beltComponent.segIndex + beltComponent.segPivotOffset;
							if (num17 < 4)
							{
								num17 = 4;
							}
							if (num17 > cargoPath.pathLength - 5 - 1)
							{
								num17 = cargoPath.pathLength - 5 - 1;
							}
							if (num18 < 4)
							{
								num18 = 4;
							}
							if (num18 > cargoPath.pathLength - 5 - 1)
							{
								num18 = cargoPath.pathLength - 5 - 1;
							}
							if (num19 < 4)
							{
								num19 = 4;
							}
							if (num19 > cargoPath.pathLength - 5 - 1)
							{
								num19 = cargoPath.pathLength - 5 - 1;
							}
							for (int m = num17; m < num18; m++)
							{
								float num20 = Vector3.Dot(lhs2, vector3);
								Vector3 vector9 = cargoPath.pointPos[m];
								Vector3 vector10 = cargoPath.pointPos[m + 1];
								Vector3 point = vector2 + vector3 * num20;
								float num21 = Kit.ClosestPoint2Straight(vector9, vector10, point);
								if (num21 >= 0f && num21 <= 1f)
								{
									vector4 = vector9 + (vector10 - vector9) * num21;
									vector4 -= vector4.normalized * 0.15f;
									quaternion = Quaternion.Slerp(cargoPath.pointRot[m], cargoPath.pointRot[m + 1], num21);
									Quaternion identity = Quaternion.identity;
									Vector3 zero = Vector3.zero;
									identity = quaternion * Quaternion.Euler(0f, 90f, 0f);
									zero = identity.Forward();
									if (Vector3.Angle(vector8, zero) < 40f)
									{
										quaternion = identity;
									}
									identity = quaternion * Quaternion.Euler(0f, 180f, 0f);
									zero = identity.Forward();
									if (Vector3.Angle(vector8, zero) < 40f)
									{
										quaternion = identity;
									}
									identity = quaternion * Quaternion.Euler(0f, -90f, 0f);
									zero = identity.Forward();
									if (Vector3.Angle(vector8, zero) < 40f)
									{
										quaternion = identity;
									}
									num3 = m - num19;
								}
							}
						}
						else if (num5 >= 0)
						{
						}
					}
					else
					{
						Pose pose2 = default(Pose);
						Pose[] array3 = null;
						if (num5 != 0)
						{
							pose2 = GetObjectPose(num5);
							array3 = GetLocalSlots(num5);
						}
						else if (buildPreview2 != null)
						{
							pose2 = new Pose(buildPreview2.lpos, buildPreview2.lrot);
							array3 = buildPreview2.desc.slotPoses;
						}
						if (array3 != null && array3.Length != 0)
						{
							vector4 = pose2.position + pose2.rotation * array3[num6].position;
							quaternion = pose2.rotation * array3[num6].rotation;
							num = num5;
							buildPreview = buildPreview2;
							num2 = num6;
							num3 = 0;
							flag3 = true;
						}
					}
				}
				if (!flag3)
				{
					break;
				}
				if (flag)
				{
					bp.lpos2 = vector4;
					bp.lrot2 = quaternion * Quaternion.Euler(0f, 180f, 0f);
					bp.output = buildPreview;
					if (bp.output == null)
					{
						bp.outputObjId = num;
					}
					bp.outputToSlot = num2;
					bp.outputFromSlot = 0;
					bp.outputOffset = num3;
					flag = false;
					continue;
				}
				bp.lpos = vector4;
				bp.lrot = quaternion;
				bp.input = buildPreview;
				if (bp.input == null)
				{
					bp.inputObjId = num;
				}
				bp.inputFromSlot = num2;
				bp.inputToSlot = 1;
				bp.inputOffset = num3;
				flag2 = false;
				break;
			}
			while (flag2);
		}
		if (flag || flag2)
		{
			bp.condition = EBuildCondition.NeedConn;
		}
		else
		{
			bp.condition = EBuildCondition.Ok;
		}
	}

	public void ActiveColliders(BuildModel model)
	{
		if (planet == null || factory == null || planet.physics == null)
		{
			return;
		}
		planet.physics.nearColliderLogic.ActiveBuildPreviewsNear(bpPool, bpCursor);
		model.previewModelCursor = 0;
		for (int i = 0; i < bpCursor; i++)
		{
			BuildPreview buildPreview = bpPool[i];
			if (buildPreview.condition != EBuildCondition.BlueprintBPOverlap)
			{
				if (buildPreview.needModel)
				{
					model.AddPreviewModel(buildPreview, needRenderer: false);
				}
				else if (dotsCursor > 1 && buildPreview.desc.isBelt)
				{
					model.AddPreviewModel(buildPreview, needRenderer: false);
				}
			}
		}
	}

	public void DeactiveColliders(BuildModel model)
	{
		model.ClearAllPreviewsModels();
	}

	public bool CheckBuildConditions()
	{
		GameHistoryData history = base.actionBuild.history;
		bool flag = false;
		latitudeCount = PlanetGrid.DetermineLongitudeSegmentCount(0, segment) * 5 / 2;
		bool flag2 = false;
		Vector3 vector = Vector3.zero;
		if (planet.id == planet.galaxy.birthPlanetId && history.SpaceCapsuleExist())
		{
			vector = planet.birthPoint;
			flag2 = true;
		}
		for (int i = 0; i < bpCursor; i++)
		{
			BuildPreview buildPreview = bpPool[i];
			if (buildPreview.condition == EBuildCondition.Ok && buildPreview.desc.isInserter)
			{
				bool num = buildPreview.input == null;
				bool flag3 = buildPreview.output == null;
				if (num)
				{
					buildPreview.inputObjId = 0;
					MatchInserter(buildPreview);
				}
				if (flag3)
				{
					buildPreview.outputObjId = 0;
					MatchInserter(buildPreview);
				}
			}
		}
		int num2 = factory.digitalSystem.markers.count;
		int num3 = factory.defenseSystem.fieldGenerators.count;
		PrebuildData[] prebuildPool = factory.prebuildPool;
		int prebuildCursor = factory.prebuildCursor;
		for (int j = 1; j < prebuildCursor; j++)
		{
			if (prebuildPool[j].id == j)
			{
				PrefabDesc prefabDesc = PlanetFactory.PrefabDescByModelIndex[prebuildPool[j].modelIndex];
				if (prefabDesc.isMarker)
				{
					num2++;
				}
				else if (prefabDesc.isFieldGenerator)
				{
					num3++;
				}
			}
		}
		for (int k = 0; k < bpCursor; k++)
		{
			BuildPreview buildPreview2 = bpPool[k];
			if (buildPreview2.condition != EBuildCondition.Ok)
			{
				if (buildPreview2.desc.isInserter && buildPreview2.condition == EBuildCondition.ErrorInserterData)
				{
					AddErrorMessage(buildPreview2.condition, buildPreview2);
				}
				continue;
			}
			Vector3 lpos = buildPreview2.lpos;
			Quaternion lrot = buildPreview2.lrot;
			Vector3 lpos2 = buildPreview2.lpos2;
			Quaternion lrot2 = buildPreview2.lrot2;
			Pose pose = new Pose(buildPreview2.lpos, buildPreview2.lrot);
			Pose pose2 = new Pose(buildPreview2.lpos2, buildPreview2.lrot2);
			Vector3 forward = pose.forward;
			_ = pose2.forward;
			Vector3 up = pose.up;
			Vector3 vector2 = Vector3.Lerp(lpos, lpos2, 0.5f);
			Vector3 forward2 = lpos2 - lpos;
			if (forward2.sqrMagnitude < 0.0001f)
			{
				forward2 = Maths.SphericalRotation(lpos, 0f).Forward();
			}
			Quaternion quaternion = Quaternion.LookRotation(forward2, (lrot * Vector3.up + lrot2 * Vector3.up).normalized);
			bool flag4 = planet != null && planet.type == EPlanetType.Gas;
			if (lpos.sqrMagnitude < 1f)
			{
				buildPreview2.condition = EBuildCondition.Failure;
				AddErrorMessage(buildPreview2.condition);
				continue;
			}
			bool flag5 = buildPreview2.desc.minerType == EMinerType.None && buildPreview2.desc.addonType == EAddonType.None && !buildPreview2.desc.isBelt && !buildPreview2.desc.isSplitter && !buildPreview2.desc.isStation && !buildPreview2.desc.isSilo && !buildPreview2.desc.multiLevel && !buildPreview2.desc.isPiler && !buildPreview2.desc.isBattleBase;
			if (buildPreview2.desc.isSpraycoster || buildPreview2.desc.isTurret)
			{
				Vector3 reshapeData = SpraycoaterComponent.GetReshapeData(buildPreview2.lpos, buildPreview2.lrot);
				if (Mathf.Abs(reshapeData.x) > 0.265f || Mathf.Abs(reshapeData.y) > 0.265f)
				{
					buildPreview2.condition = EBuildCondition.TooSkew;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
			}
			if (buildPreview2.desc.veinMiner)
			{
				Array.Clear(BuildTool._tmp_ids, 0, BuildTool._tmp_ids.Length);
				PrebuildData prebuildData = new PrebuildData
				{
					isDestroyed = false
				};
				int paramCount = 0;
				if (buildPreview2.desc.isVeinCollector)
				{
					Vector3 vector3 = lpos + forward * -10f;
					Vector3 rhs = -forward;
					Vector3 right = pose.right;
					int veinsInAreaNonAlloc = base.actionBuild.nearcdLogic.GetVeinsInAreaNonAlloc(vector3, 18f, ref BuildTool._tmp_ids);
					prebuildData.InitParametersArray(veinsInAreaNonAlloc);
					VeinData[] veinPool = factory.veinPool;
					EVeinType eVeinType = EVeinType.None;
					for (int l = 0; l < veinsInAreaNonAlloc; l++)
					{
						if (BuildTool._tmp_ids[l] != 0 && veinPool[BuildTool._tmp_ids[l]].id == BuildTool._tmp_ids[l])
						{
							if (veinPool[BuildTool._tmp_ids[l]].type == EVeinType.Oil)
							{
								continue;
							}
							Vector3 lhs = veinPool[BuildTool._tmp_ids[l]].pos - vector3;
							float sqrMagnitude = lhs.sqrMagnitude;
							float num4 = Mathf.Abs(Vector3.Dot(lhs, rhs));
							float num5 = Mathf.Abs(Vector3.Dot(lhs, right));
							if (sqrMagnitude > 100f || num4 > 7.75f || num5 > 6.25f)
							{
								continue;
							}
							if (eVeinType != veinPool[BuildTool._tmp_ids[l]].type)
							{
								if (eVeinType == EVeinType.None)
								{
									eVeinType = veinPool[BuildTool._tmp_ids[l]].type;
								}
								else
								{
									buildPreview2.condition = EBuildCondition.NeedSingleResource;
									AddErrorMessage(buildPreview2.condition, buildPreview2);
								}
							}
							prebuildData.parameters[paramCount++] = BuildTool._tmp_ids[l];
						}
						else
						{
							Assert.CannotBeReached();
						}
					}
				}
				else
				{
					Vector3 vector4 = lpos + forward * -1.2f;
					Vector3 rhs2 = -forward;
					Vector3 vector5 = up;
					int veinsInAreaNonAlloc2 = base.actionBuild.nearcdLogic.GetVeinsInAreaNonAlloc(vector4, 12f, ref BuildTool._tmp_ids);
					prebuildData.InitParametersArray(veinsInAreaNonAlloc2);
					VeinData[] veinPool2 = factory.veinPool;
					EVeinType eVeinType2 = EVeinType.None;
					for (int m = 0; m < veinsInAreaNonAlloc2; m++)
					{
						if (BuildTool._tmp_ids[m] != 0 && veinPool2[BuildTool._tmp_ids[m]].id == BuildTool._tmp_ids[m])
						{
							if (veinPool2[BuildTool._tmp_ids[m]].type == EVeinType.Oil)
							{
								continue;
							}
							Vector3 rhs3 = veinPool2[BuildTool._tmp_ids[m]].pos - vector4;
							float num6 = Vector3.Dot(vector5, rhs3);
							rhs3 -= vector5 * num6;
							float sqrMagnitude2 = rhs3.sqrMagnitude;
							float num7 = Vector3.Dot(rhs3.normalized, rhs2);
							if (sqrMagnitude2 > 60.0625f || num7 < 0.73f || Mathf.Abs(num6) > 2f)
							{
								continue;
							}
							if (eVeinType2 != veinPool2[BuildTool._tmp_ids[m]].type)
							{
								if (eVeinType2 == EVeinType.None)
								{
									eVeinType2 = veinPool2[BuildTool._tmp_ids[m]].type;
								}
								else
								{
									buildPreview2.condition = EBuildCondition.NeedResource;
									AddErrorMessage(buildPreview2.condition, buildPreview2);
								}
							}
							prebuildData.parameters[paramCount++] = BuildTool._tmp_ids[m];
						}
						else
						{
							Assert.CannotBeReached();
						}
					}
				}
				prebuildData.paramCount = paramCount;
				prebuildData.ArrangeParametersArray();
				if (buildPreview2.paramCount > 0 && buildPreview2.desc.isVeinCollector)
				{
					if (prebuildData.paramCount > 0)
					{
						Array.Resize(ref buildPreview2.parameters, 2048 + prebuildData.paramCount);
						Array.Copy(prebuildData.parameters, 0, buildPreview2.parameters, 2048, prebuildData.paramCount);
						buildPreview2.paramCount = 2048 + prebuildData.paramCount;
					}
				}
				else
				{
					buildPreview2.parameters = prebuildData.parameters;
					buildPreview2.paramCount = prebuildData.paramCount;
				}
				Array.Clear(BuildTool._tmp_ids, 0, BuildTool._tmp_ids.Length);
				if (prebuildData.paramCount == 0)
				{
					buildPreview2.condition = EBuildCondition.NeedResource;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
			}
			else if (buildPreview2.desc.oilMiner)
			{
				Array.Clear(BuildTool._tmp_ids, 0, BuildTool._tmp_ids.Length);
				Vector3 vector6 = lpos;
				Vector3 vector7 = -up;
				int veinsInAreaNonAlloc3 = base.actionBuild.nearcdLogic.GetVeinsInAreaNonAlloc(vector6, 10f, ref BuildTool._tmp_ids);
				PrebuildData prebuildData2 = default(PrebuildData);
				prebuildData2.isDestroyed = false;
				prebuildData2.InitParametersArray(veinsInAreaNonAlloc3);
				VeinData[] veinPool3 = factory.veinPool;
				int num8 = 0;
				float num9 = 0.1f;
				for (int n = 0; n < veinsInAreaNonAlloc3; n++)
				{
					if (BuildTool._tmp_ids[n] != 0 && veinPool3[BuildTool._tmp_ids[n]].id == BuildTool._tmp_ids[n] && veinPool3[BuildTool._tmp_ids[n]].type == EVeinType.Oil)
					{
						Vector3 pos = veinPool3[BuildTool._tmp_ids[n]].pos;
						Vector3 vector8 = pos - vector6;
						float num10 = Vector3.Dot(vector7, vector8);
						float sqrMagnitude3 = (vector8 - vector7 * num10).sqrMagnitude;
						if (sqrMagnitude3 < num9)
						{
							num9 = sqrMagnitude3;
							num8 = BuildTool._tmp_ids[n];
						}
					}
				}
				if (num8 == 0)
				{
					buildPreview2.condition = EBuildCondition.NeedResource;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
				prebuildData2.parameters[0] = num8;
				prebuildData2.paramCount = 1;
				prebuildData2.ArrangeParametersArray();
				buildPreview2.parameters = prebuildData2.parameters;
				buildPreview2.paramCount = prebuildData2.paramCount;
				Array.Clear(BuildTool._tmp_ids, 0, BuildTool._tmp_ids.Length);
			}
			if (buildPreview2.desc.isTank || buildPreview2.desc.isStorage || buildPreview2.desc.isLab || buildPreview2.desc.isSplitter)
			{
				int num11 = (buildPreview2.desc.isLab ? history.labLevel : history.storageLevel);
				int num12 = (buildPreview2.desc.isLab ? 15 : 8);
				int num13 = 0;
				float num14 = buildPreview2.lpos.magnitude - 200.2f;
				if (buildPreview2.desc.isTank)
				{
					num13 = Mathf.RoundToInt(num14 / 4f);
				}
				if (buildPreview2.desc.isStorage)
				{
					if (buildPreview2.desc.storageRow == 3)
					{
						num13 = Mathf.RoundToInt(num14 / 2.666667f);
					}
					if (buildPreview2.desc.storageRow == 6)
					{
						num13 = Mathf.RoundToInt(num14 / 4f);
					}
				}
				if (buildPreview2.desc.isLab)
				{
					num13 = Mathf.RoundToInt(num14 / 4f);
				}
				if (buildPreview2.desc.isSplitter)
				{
					num13 = Mathf.RoundToInt(num14 / 2.666667f);
				}
				if (num13 >= num11)
				{
					flag = num11 >= num12;
					buildPreview2.condition = EBuildCondition.OutOfVerticalConstructionHeight;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
			}
			if (planet != null)
			{
				float num15 = history.buildMaxHeight + 0.5f + planet.realRadius * (flag4 ? 1.025f : 1f);
				if (lpos.sqrMagnitude > num15 * num15)
				{
					buildPreview2.condition = EBuildCondition.OutOfReach;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
			}
			if (buildPreview2.desc.isBelt)
			{
				if (buildPreview2.output != null && buildPreview2.output.desc.isBelt)
				{
					if ((buildPreview2.output.lpos - buildPreview2.lpos).sqrMagnitude > 5.3f)
					{
						buildPreview2.condition = EBuildCondition.TooFar;
						AddErrorMessage(buildPreview2.condition, buildPreview2);
						continue;
					}
					if (!history.beltVerticalConstruction && Mathf.Abs(Vector3.Dot(buildPreview2.lpos.normalized, (buildPreview2.output.lpos - buildPreview2.lpos).normalized)) > 0.6f)
					{
						buildPreview2.condition = EBuildCondition.TooSteep;
						AddErrorMessage(buildPreview2.condition, buildPreview2);
						continue;
					}
				}
				if (buildPreview2.output != null && !buildPreview2.output.desc.isBelt && (buildPreview2.output.lpos - buildPreview2.lpos).sqrMagnitude > 16f)
				{
					if (buildPreview2.output.item.ID != 2307)
					{
						buildPreview2.condition = EBuildCondition.TooFar;
						AddErrorMessage(buildPreview2.condition, buildPreview2);
						continue;
					}
					if ((buildPreview2.output.lpos - buildPreview2.lpos).sqrMagnitude > 28f)
					{
						buildPreview2.condition = EBuildCondition.TooFar;
						AddErrorMessage(buildPreview2.condition, buildPreview2);
						continue;
					}
				}
				if (buildPreview2.input != null && !buildPreview2.input.desc.isBelt && (buildPreview2.input.lpos - buildPreview2.lpos).sqrMagnitude > 16f)
				{
					if (buildPreview2.input.item.ID != 2307)
					{
						buildPreview2.condition = EBuildCondition.TooFar;
						AddErrorMessage(buildPreview2.condition, buildPreview2);
						continue;
					}
					if ((buildPreview2.input.lpos - buildPreview2.lpos).sqrMagnitude > 28f)
					{
						buildPreview2.condition = EBuildCondition.TooFar;
						AddErrorMessage(buildPreview2.condition, buildPreview2);
						continue;
					}
				}
			}
			if (buildPreview2.desc.hasBuildCollider)
			{
				ColliderData[] buildColliders = buildPreview2.desc.buildColliders;
				for (int num16 = 0; num16 < buildColliders.Length; num16++)
				{
					ColliderData colliderData = buildPreview2.desc.buildColliders[num16];
					if (buildPreview2.desc.isInserter)
					{
						colliderData.ext = new Vector3(colliderData.ext.x, colliderData.ext.y, Vector3.Distance(lpos2, lpos) * 0.5f + colliderData.ext.z - 0.5f);
						if (ObjectIsBelt(buildPreview2.inputObjId) || (buildPreview2.input != null && buildPreview2.input.desc.isBelt))
						{
							colliderData.pos.z -= 0.35f;
							colliderData.ext.z += 0.35f;
						}
						else if (buildPreview2.inputObjId == 0 && buildPreview2.input == null)
						{
							colliderData.pos.z -= 0.35f;
							colliderData.ext.z += 0.35f;
						}
						if (ObjectIsBelt(buildPreview2.outputObjId) || (buildPreview2.output != null && buildPreview2.output.desc.isBelt))
						{
							colliderData.pos.z += 0.35f;
							colliderData.ext.z += 0.35f;
						}
						else if (buildPreview2.outputObjId == 0 && buildPreview2.output == null)
						{
							colliderData.pos.z += 0.35f;
							colliderData.ext.z += 0.35f;
						}
						if (colliderData.ext.z < 0.1f)
						{
							colliderData.ext.z = 0.1f;
						}
						colliderData.pos = vector2 + quaternion * colliderData.pos;
						colliderData.q = quaternion * colliderData.q;
						colliderData.DebugDraw();
					}
					else
					{
						colliderData.pos = lpos + lrot * colliderData.pos;
						colliderData.q = lrot * colliderData.q;
					}
					int mask = 395264;
					if (buildPreview2.desc.veinMiner || buildPreview2.desc.oilMiner)
					{
						mask = 393216;
					}
					Array.Clear(BuildTool._tmp_cols, 0, BuildTool._tmp_cols.Length);
					int num17 = ((!buildPreview2.desc.isBelt) ? Physics.OverlapBoxNonAlloc(colliderData.pos, colliderData.ext, BuildTool._tmp_cols, colliderData.q, mask, QueryTriggerInteraction.Collide) : Physics.OverlapSphereNonAlloc(buildPreview2.lpos + buildPreview2.lpos.normalized * 0.2f, 0.23f, BuildTool._tmp_cols, 395264, QueryTriggerInteraction.Collide));
					if (num17 > 0)
					{
						bool flag6 = false;
						bool flag7 = false;
						PlanetPhysics physics = base.player.planetData.physics;
						ColliderData cd;
						for (int num18 = 0; num18 < num17 && buildPreview2.coverObjId == 0; num18++)
						{
							bool colliderData2 = physics.GetColliderData(BuildTool._tmp_cols[num18], out cd);
							int num19 = 0;
							if (colliderData2 && cd.isForBuild)
							{
								if (cd.objType == EObjectType.None)
								{
									num19 = cd.objId;
								}
								else if (cd.objType == EObjectType.Prebuild)
								{
									num19 = -cd.objId;
								}
								else if (cd.objType == EObjectType.Enemy)
								{
									num19 = cd.objId;
								}
								else if (cd.objType == EObjectType.Ruin)
								{
									num19 = cd.objId;
								}
							}
							if (buildPreview2.desc.isBelt && num19 != 0 && (cd.objType == EObjectType.None || cd.objType == EObjectType.Prebuild))
							{
								PrefabDesc prefabDesc2 = GetPrefabDesc(num19);
								if (prefabDesc2.addonType == EAddonType.Belt)
								{
									Pose objectPose = GetObjectPose(num19);
									Pose[] addonAreaColPoses = prefabDesc2.addonAreaColPoses;
									Vector3[] addonAreaSize = prefabDesc2.addonAreaSize;
									bool flag8 = false;
									for (int num20 = 0; num20 < addonAreaColPoses.Length; num20++)
									{
										Vector3 lineStart = objectPose.position + objectPose.rotation * (addonAreaColPoses[num20].position + addonAreaColPoses[num20].forward * addonAreaSize[num20].z * 3f);
										Vector3 lineEnd = objectPose.position + objectPose.rotation * (addonAreaColPoses[num20].position - addonAreaColPoses[num20].forward * addonAreaSize[num20].z * 3f);
										float num21 = Maths.DistancePointLine(buildPreview2.lpos, lineStart, lineEnd);
										flag8 = flag8 || num21 < 0.3f;
									}
									if (flag8)
									{
										continue;
									}
								}
							}
							if (buildPreview2.desc.addonType == EAddonType.Belt && num19 != 0 && (cd.objType == EObjectType.None || cd.objType == EObjectType.Prebuild))
							{
								flag7 = true;
								if (GetPrefabDesc(num19).isBelt && GetBeltInputCount(num19) < 2)
								{
									Pose objectPose2 = GetObjectPose(num19);
									bool hasOutput;
									Pose beltOutputBeltPose = GetBeltOutputBeltPose(num19, out hasOutput);
									bool hasInput;
									Pose beltInputBeltPose = GetBeltInputBeltPose(num19, out hasInput);
									Pose[] addonAreaColPoses2 = buildPreview2.desc.addonAreaColPoses;
									Vector3[] addonAreaSize2 = buildPreview2.desc.addonAreaSize;
									bool flag9 = false;
									for (int num22 = 0; num22 < addonAreaColPoses2.Length; num22++)
									{
										bool flag10 = true;
										Vector3 lineStart2 = buildPreview2.lpos + buildPreview2.lrot * (addonAreaColPoses2[num22].position + addonAreaColPoses2[num22].forward * addonAreaSize2[num22].z * 4.5f);
										Vector3 lineEnd2 = buildPreview2.lpos + buildPreview2.lrot * (addonAreaColPoses2[num22].position - addonAreaColPoses2[num22].forward * addonAreaSize2[num22].z * 4.5f);
										float num23 = Maths.DistancePointLine(objectPose2.position, lineStart2, lineEnd2);
										flag10 = flag10 && num23 < 0.3f;
										if (flag10 && (objectPose2.position - buildPreview2.lpos).magnitude < 2.5f)
										{
											if (hasOutput)
											{
												num23 = Maths.DistancePointLine(beltOutputBeltPose.position, lineStart2, lineEnd2);
												flag10 = flag10 && num23 < 0.3f;
											}
											if (hasInput)
											{
												num23 = Maths.DistancePointLine(beltInputBeltPose.position, lineStart2, lineEnd2);
												flag10 = flag10 && num23 < 0.3f;
											}
										}
										if ((buildPreview2.lpos + buildPreview2.lrot * buildPreview2.desc.addonAreaPoses[num22].position - objectPose2.position).sqrMagnitude < 0.05f && flag10)
										{
											buildPreview2.addonObjId = num19;
										}
										flag9 = flag9 || flag10;
									}
									if (flag9)
									{
										continue;
									}
								}
							}
							Collider collider = BuildTool._tmp_cols[num18];
							if (collider.gameObject.layer == 18)
							{
								BuildPreviewModel component = collider.GetComponent<BuildPreviewModel>();
								if (component != null && component.index == buildPreview2.previewIndex)
								{
									continue;
								}
								if (buildPreview2.desc.addonType == EAddonType.Belt)
								{
									flag7 = true;
									if (component.buildPreview.desc.isBelt && AddonPass(buildPreview2, component))
									{
										continue;
									}
								}
								if ((buildPreview2.desc.isInserter && !component.buildPreview.desc.isInserter) || (!buildPreview2.desc.isInserter && component.buildPreview.desc.isInserter) || (!buildPreview2.desc.isBelt && component.buildPreview.desc.isBelt))
								{
									continue;
								}
								if (dotsCursor > 1 && buildPreview2.desc.isBelt && component != null && component.buildPreview.desc.isBelt)
								{
									int num24 = buildPreview2.bpgpuiModelId - 1;
									int num25 = component.buildPreview.bpgpuiModelId - 1;
									if (num24 / blueprint.buildings.Length == num25 / blueprint.buildings.Length)
									{
										continue;
									}
								}
								if (buildPreview2.desc.isBelt && component.buildPreview.desc.addonType == EAddonType.Belt && AddonPass(buildPreview2, component))
								{
									continue;
								}
							}
							else if (buildPreview2.desc.isInserter)
							{
								if (num19 != 0 && (cd.objType == EObjectType.None || cd.objType == EObjectType.Prebuild) && (num19 == buildPreview2.inputObjId || num19 == buildPreview2.outputObjId || (buildPreview2.input != null && buildPreview2.input.objId == num19) || (buildPreview2.output != null && buildPreview2.output.objId == num19) || (buildPreview2.input != null && buildPreview2.input.coverObjId == num19) || (buildPreview2.output != null && buildPreview2.output.coverObjId == num19)))
								{
									continue;
								}
							}
							else if (buildPreview2.desc.geothermal)
							{
								if (num19 != 0 && cd.objType == EObjectType.Enemy)
								{
									EnemyData enemyData = factory.GetEnemyData(num19);
									if (enemyData.dfGBaseId != 0 && factory.enemySystem.CheckBaseCanRemoved(enemyData.dfGBaseId) == 0)
									{
										continue;
									}
								}
								else if (num19 != 0 && cd.objType == EObjectType.Ruin && factory.GetRuinData(num19).modelIndex == 406)
								{
									continue;
								}
							}
							flag6 = true;
							bool objectIsDestoryed = GetObjectIsDestoryed(num19);
							if (flag5 && num19 != 0 && !objectIsDestoryed && (cd.objType == EObjectType.None || cd.objType == EObjectType.Prebuild))
							{
								ItemProto itemProto = GetItemProto(num19);
								if (buildPreview2.item.IsSimilar(itemProto))
								{
									Pose objectPose3 = GetObjectPose(num19);
									Pose objectPose4 = GetObjectPose2(num19);
									if ((double)(objectPose3.position - buildPreview2.lpos).sqrMagnitude < 0.01 && (double)(objectPose4.position - buildPreview2.lpos2).sqrMagnitude < 0.01 && ((double)(objectPose3.forward - forward).sqrMagnitude < 1E-06 || buildPreview2.desc.isInserter))
									{
										if (buildPreview2.item.ID == itemProto.ID)
										{
											buildPreview2.coverObjId = num19;
											buildPreview2.willRemoveCover = false;
											flag6 = false;
										}
										else
										{
											buildPreview2.coverObjId = num19;
											buildPreview2.willRemoveCover = true;
											flag6 = false;
										}
										break;
									}
								}
							}
							if (objectIsDestoryed && num19 != 0 && cd.objType == EObjectType.Prebuild)
							{
								ItemProto itemProto2 = GetItemProto(num19);
								if (itemProto2 != null)
								{
									bool flag11 = itemProto2.Upgrades.Length != 0;
									if (buildPreview2.item.IsSimilar(itemProto2) && flag11 && flag5)
									{
										Pose objectPose5 = GetObjectPose(num19);
										Pose objectPose6 = GetObjectPose2(num19);
										if ((double)(objectPose5.position - buildPreview2.lpos).sqrMagnitude < 0.01 && (double)(objectPose6.position - buildPreview2.lpos2).sqrMagnitude < 0.01 && ((double)(objectPose5.forward - forward).sqrMagnitude < 1E-06 || buildPreview2.desc.isInserter))
										{
											if (buildPreview2.item.ID == itemProto2.ID)
											{
												buildPreview2.coverObjId = num19;
												buildPreview2.willRemoveCover = false;
												buildPreview2.willReconstructCover = true;
												flag6 = false;
											}
											else
											{
												buildPreview2.coverObjId = num19;
												buildPreview2.willRemoveCover = true;
												buildPreview2.willReconstructCover = true;
												flag6 = false;
											}
											break;
										}
									}
								}
							}
							if (!buildPreview2.desc.isBelt || num19 == 0 || (cd.objType != EObjectType.None && cd.objType != EObjectType.Prebuild) || (buildPreview2.input != null && buildPreview2.output != null))
							{
								continue;
							}
							PrefabDesc prefabDesc3 = GetPrefabDesc(num19);
							if (!prefabDesc3.isBelt || prefabDesc3 != buildPreview2.desc)
							{
								continue;
							}
							bool isOutput;
							int otherObjId;
							int otherSlot;
							if (buildPreview2.input == null && buildPreview2.output != null)
							{
								factory.ReadObjectConn(num19, 0, out isOutput, out otherObjId, out otherSlot);
								if (otherObjId == 0)
								{
									buildPreview2.coverObjId = num19;
									buildPreview2.willRemoveCover = false;
									flag6 = false;
									break;
								}
							}
							if (buildPreview2.input == null && buildPreview2.output == null)
							{
								factory.ReadObjectConn(num19, 1, out isOutput, out otherObjId, out otherSlot);
								if (otherObjId == 0)
								{
									buildPreview2.coverObjId = num19;
									buildPreview2.willRemoveCover = false;
									flag6 = false;
									break;
								}
							}
						}
						for (int num26 = 0; num26 < num17 && buildPreview2.desc.isBelt; num26++)
						{
							bool colliderData3 = physics.GetColliderData(BuildTool._tmp_cols[num26], out cd);
							int num27 = 0;
							if (colliderData3 && cd.isForBuild)
							{
								if (cd.objType == EObjectType.None)
								{
									num27 = cd.objId;
								}
								else if (cd.objType == EObjectType.Prebuild)
								{
									num27 = -cd.objId;
								}
							}
							if (num27 == 0)
							{
								continue;
							}
							PrefabDesc prefabDesc4 = GetPrefabDesc(num27);
							if (prefabDesc4.addonType != EAddonType.Belt)
							{
								continue;
							}
							if (prefabDesc4.addonType == EAddonType.Belt)
							{
								Pose objectPose7 = GetObjectPose(num27);
								Pose[] addonAreaColPoses3 = prefabDesc4.addonAreaColPoses;
								Vector3[] addonAreaSize3 = prefabDesc4.addonAreaSize;
								bool flag12 = false;
								Vector3 rhs4 = Vector3.forward;
								if (buildPreview2.input == null && buildPreview2.output != null)
								{
									flag12 = true;
									rhs4 = (buildPreview2.output.lpos - buildPreview2.lpos).normalized;
								}
								if (buildPreview2.input != null && buildPreview2.output == null)
								{
									flag12 = true;
									rhs4 = (buildPreview2.lpos - buildPreview2.input.lpos).normalized;
								}
								bool flag13 = false;
								for (int num28 = 0; num28 < addonAreaColPoses3.Length; num28++)
								{
									Vector3 vector9 = objectPose7.position + objectPose7.rotation * (addonAreaColPoses3[num28].position + addonAreaColPoses3[num28].forward * addonAreaSize3[num28].z * 3f);
									Vector3 vector10 = objectPose7.position + objectPose7.rotation * (addonAreaColPoses3[num28].position - addonAreaColPoses3[num28].forward * addonAreaSize3[num28].z * 3f);
									float num29 = 1f;
									if (flag12)
									{
										num29 = Mathf.Abs(Vector3.Dot((vector10 - vector9).normalized, rhs4));
									}
									float num30 = Maths.DistancePointLine(buildPreview2.lpos, vector9, vector10);
									flag13 = flag13 || (num30 < 0.3f && num29 > 0.95f);
								}
								if (flag13)
								{
									continue;
								}
							}
							flag6 = true;
						}
						if (buildPreview2.desc.addonType == EAddonType.Belt && !flag6 && flag7 && buildPreview2.addonObjId == 0 && buildPreview2.addonbp == null)
						{
							flag6 = true;
						}
						if (flag6)
						{
							buildPreview2.condition = EBuildCondition.Collide;
							if (!buildPreview2.desc.isBelt && !buildPreview2.desc.isInserter)
							{
								AddErrorMessage(buildPreview2.condition, buildPreview2);
							}
							break;
						}
					}
					if (buildPreview2.desc.veinMiner && Physics.CheckBox(colliderData.pos, colliderData.ext, colliderData.q, 2048, QueryTriggerInteraction.Collide))
					{
						buildPreview2.condition = EBuildCondition.Collide;
						AddErrorMessage(buildPreview2.condition, buildPreview2);
						break;
					}
					if (buildPreview2.desc.isBelt && buildPreview2.condition != EBuildCondition.Collide)
					{
						float num31 = planet.data.QueryModifiedHeight(buildPreview2.lpos) - (planet.realRadius + 0.2f);
						if (num31 < 0f)
						{
							num31 = 0f;
						}
						num17 = Physics.OverlapSphereNonAlloc(buildPreview2.lpos + buildPreview2.lpos.normalized * (num31 + 0.4f), 0.5f, BuildTool._tmp_cols, 2048, QueryTriggerInteraction.Collide);
						if (num17 > 0)
						{
							buildPreview2.condition = EBuildCondition.Collide;
						}
					}
				}
				if (buildPreview2.condition != EBuildCondition.Ok)
				{
					continue;
				}
			}
			if (buildPreview2.coverObjId != 0)
			{
				continue;
			}
			if (buildPreview2.desc.isPowerNode && !buildPreview2.desc.isAccumulator)
			{
				if (buildPreview2.nearestPowerObjId == null || buildPreview2.nearestPowerObjId.Length != buildPreview2.nearestPowerObjId.Length || buildPreview2.nearestPowerObjId.Length < factory.powerSystem.netCursor)
				{
					buildPreview2.nearestPowerObjId = new int[factory.powerSystem.netCursor];
				}
				Array.Clear(buildPreview2.nearestPowerObjId, 0, buildPreview2.nearestPowerObjId.Length);
				float num32 = buildPreview2.desc.powerConnectDistance * buildPreview2.desc.powerConnectDistance;
				float x = lpos.x;
				float y = lpos.y;
				float z = lpos.z;
				int netCursor = factory.powerSystem.netCursor;
				PowerNetwork[] netPool = factory.powerSystem.netPool;
				PowerNodeComponent[] nodePool = factory.powerSystem.nodePool;
				PowerGeneratorComponent[] genPool = factory.powerSystem.genPool;
				float num33 = 0f;
				float num34 = 0f;
				float num35 = 0f;
				float num36 = 4900f;
				bool windForcedPower = buildPreview2.desc.windForcedPower;
				bool geothermal = buildPreview2.desc.geothermal;
				float num37 = (geothermal ? 144f : (windForcedPower ? 110.25f : 12.25f));
				for (int num38 = 1; num38 < netCursor; num38++)
				{
					if (netPool[num38] == null || netPool[num38].id == 0)
					{
						continue;
					}
					List<Node> nodes = netPool[num38].nodes;
					int count = nodes.Count;
					num36 = 4900f;
					for (int num39 = 0; num39 < count; num39++)
					{
						float num40 = x - nodes[num39].x;
						num33 = y - nodes[num39].y;
						num34 = z - nodes[num39].z;
						num35 = num40 * num40 + num33 * num33 + num34 * num34;
						if (num35 < num36 && (num35 < nodes[num39].connDistance2 || num35 < num32))
						{
							buildPreview2.nearestPowerObjId[num38] = nodePool[nodes[num39].id].entityId;
							num36 = num35;
						}
						if (!(num35 > num37))
						{
							if (windForcedPower && nodes[num39].genId > 0 && genPool[nodes[num39].genId].id == nodes[num39].genId && genPool[nodes[num39].genId].wind && num35 < 110.25f)
							{
								buildPreview2.condition = EBuildCondition.WindTooClose;
								AddErrorMessage(buildPreview2.condition, buildPreview2);
							}
							else if (geothermal && nodes[num39].genId > 0 && genPool[nodes[num39].genId].id == nodes[num39].genId && genPool[nodes[num39].genId].geothermal && num35 < 144f)
							{
								buildPreview2.condition = EBuildCondition.GeothermalTooClose;
								AddErrorMessage(buildPreview2.condition, buildPreview2);
							}
							else if (!buildPreview2.desc.isPowerGen && nodes[num39].genId == 0 && num35 < 12.25f)
							{
								buildPreview2.condition = EBuildCondition.PowerTooClose;
								AddErrorMessage(buildPreview2.condition, buildPreview2);
							}
							else if (num35 < 12.25f)
							{
								buildPreview2.condition = EBuildCondition.PowerTooClose;
								AddErrorMessage(buildPreview2.condition, buildPreview2);
							}
						}
					}
				}
				num36 = 4900f;
				for (int num41 = 1; num41 < prebuildCursor; num41++)
				{
					if (prebuildPool[num41].id != num41 || prebuildPool[num41].protoId < 2199 || prebuildPool[num41].protoId > 2299)
					{
						continue;
					}
					float num42 = x - prebuildPool[num41].pos.x;
					num33 = y - prebuildPool[num41].pos.y;
					num34 = z - prebuildPool[num41].pos.z;
					num35 = num42 * num42 + num33 * num33 + num34 * num34;
					if (!(num35 < num37) && !(num35 < num36))
					{
						continue;
					}
					ItemProto itemProto3 = LDB.items.Select(prebuildPool[num41].protoId);
					if (itemProto3 == null || !itemProto3.prefabDesc.isPowerNode)
					{
						continue;
					}
					if (num35 < num36 && (num35 < itemProto3.prefabDesc.powerConnectDistance * itemProto3.prefabDesc.powerConnectDistance || num35 < num32))
					{
						buildPreview2.nearestPowerObjId[0] = -num41;
						num36 = num35;
					}
					if (!(num35 > num37))
					{
						if (windForcedPower && itemProto3.prefabDesc.windForcedPower && num35 < 110.25f)
						{
							buildPreview2.condition = EBuildCondition.WindTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
						else if (geothermal && itemProto3.prefabDesc.geothermal && num35 < 144f)
						{
							buildPreview2.condition = EBuildCondition.GeothermalTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
						else if (!buildPreview2.desc.isPowerGen && !itemProto3.prefabDesc.isPowerGen && num35 < 12.25f)
						{
							buildPreview2.condition = EBuildCondition.PowerTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
						else if (num35 < 12.25f)
						{
							buildPreview2.condition = EBuildCondition.PowerTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
					}
				}
				for (int num43 = 0; num43 < bpCursor; num43++)
				{
					if (num43 == k)
					{
						continue;
					}
					BuildPreview buildPreview3 = bpPool[num43];
					if (buildPreview3.item.ID < 2199 || buildPreview3.item.ID > 2299)
					{
						continue;
					}
					float num44 = x - buildPreview3.lpos.x;
					num33 = y - buildPreview3.lpos.y;
					num34 = z - buildPreview3.lpos.z;
					num35 = num44 * num44 + num33 * num33 + num34 * num34;
					if (!(num35 < num37) || buildPreview3.coverbp == buildPreview2 || buildPreview2.coverbp == buildPreview3)
					{
						continue;
					}
					ItemProto item = buildPreview3.item;
					if (item != null && item.prefabDesc.isPowerNode)
					{
						if (windForcedPower && item.prefabDesc.windForcedPower && num35 < 110.25f)
						{
							buildPreview2.condition = EBuildCondition.WindTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
						else if (geothermal && item.prefabDesc.geothermal && num35 < 144f)
						{
							buildPreview2.condition = EBuildCondition.GeothermalTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
						else if (!buildPreview2.desc.isPowerGen && !item.prefabDesc.isPowerGen && num35 < 12.25f)
						{
							buildPreview2.condition = EBuildCondition.PowerTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
						else if (num35 < 12.25f)
						{
							buildPreview2.condition = EBuildCondition.PowerTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
					}
				}
			}
			if (buildPreview2.desc.isCollectStation)
			{
				if (planet == null || planet.gasItems == null || planet.gasItems.Length == 0)
				{
					buildPreview2.condition = EBuildCondition.OutOfReach;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
				for (int num45 = 0; num45 < planet.gasItems.Length; num45++)
				{
					double num46 = 0.0;
					if ((double)buildPreview2.desc.stationCollectSpeed * planet.gasTotalHeat != 0.0)
					{
						num46 = 1.0 - (double)buildPreview2.desc.workEnergyPerTick / ((double)buildPreview2.desc.stationCollectSpeed * planet.gasTotalHeat * (1.0 / 60.0));
					}
					if (num46 <= 0.0)
					{
						buildPreview2.condition = EBuildCondition.NotEnoughEnergyToWorkCollection;
					}
				}
				float y2 = cursorTarget.y;
				if (y2 > 0.1f || y2 < -0.1f)
				{
					buildPreview2.condition = EBuildCondition.BuildInEquator;
					continue;
				}
			}
			if (buildPreview2.desc.isFieldGenerator)
			{
				DataPool<FieldGeneratorComponent> fieldGenerators = factory.defenseSystem.fieldGenerators;
				EntityData[] entityPool = factory.entityPool;
				int cursor = fieldGenerators.cursor;
				float num47 = 1296f;
				float num48 = float.MaxValue;
				for (int num49 = 1; num49 < cursor; num49++)
				{
					if (fieldGenerators.buffer[num49].ID == num49 && (entityPool[fieldGenerators.buffer[num49].entityId].pos - lpos).sqrMagnitude < num48)
					{
						num48 = (entityPool[fieldGenerators.buffer[num49].entityId].pos - lpos).sqrMagnitude;
					}
				}
				for (int num50 = 1; num50 < prebuildCursor; num50++)
				{
					if (prebuildPool[num50].id == num50 && PlanetFactory.PrefabDescByModelIndex[prebuildPool[num50].modelIndex].isFieldGenerator)
					{
						float num51 = lpos.x - prebuildPool[num50].pos.x;
						float num52 = lpos.y - prebuildPool[num50].pos.y;
						float num53 = lpos.z - prebuildPool[num50].pos.z;
						float num54 = num51 * num51 + num52 * num52 + num53 * num53;
						if (num54 < num48)
						{
							num48 = num54;
						}
					}
				}
				if (num48 < num47)
				{
					buildPreview2.condition = EBuildCondition.FieldGeneratorTooClose;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
				}
				else if (num3 >= 80)
				{
					buildPreview2.condition = EBuildCondition.ExceededMaximum;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
				}
				else
				{
					buildPreview2.condition = EBuildCondition.Ok;
					num3++;
				}
				for (int num55 = 0; num55 < bpCursor; num55++)
				{
					if (num55 == k)
					{
						continue;
					}
					BuildPreview buildPreview4 = bpPool[num55];
					if (buildPreview4.desc.isFieldGenerator)
					{
						float num56 = lpos.x - buildPreview4.lpos.x;
						float num57 = lpos.y - buildPreview4.lpos.y;
						float num58 = lpos.z - buildPreview4.lpos.z;
						if (num56 * num56 + num57 * num57 + num58 * num58 < num47)
						{
							buildPreview2.condition = EBuildCondition.FieldGeneratorTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
					}
				}
			}
			if (buildPreview2.desc.isMarker)
			{
				if (num2 >= 256)
				{
					buildPreview2.condition = EBuildCondition.ExceededMaximum;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
				}
				else
				{
					buildPreview2.condition = EBuildCondition.Ok;
					num2++;
				}
			}
			if (buildPreview2.desc.isBattleBase)
			{
				BattleBaseComponent[] buffer = factory.defenseSystem.battleBases.buffer;
				EntityData[] entityPool2 = factory.entityPool;
				int cursor2 = factory.defenseSystem.battleBases.cursor;
				float num59 = 100f;
				float num60 = float.MaxValue;
				for (int num61 = 1; num61 < cursor2; num61++)
				{
					BattleBaseComponent battleBaseComponent = buffer[num61];
					if (battleBaseComponent != null && battleBaseComponent.ID != 0 && battleBaseComponent.ID == num61 && (entityPool2[battleBaseComponent.entityId].pos - lpos).sqrMagnitude < num60)
					{
						num60 = (entityPool2[battleBaseComponent.entityId].pos - lpos).sqrMagnitude;
					}
				}
				for (int num62 = 0; num62 < prebuildCursor; num62++)
				{
					PrebuildData prebuildData3 = prebuildPool[num62];
					if (prebuildData3.id != 0 && PlanetFactory.PrefabDescByModelIndex[prebuildData3.modelIndex].isBattleBase && (prebuildPool[num62].pos - lpos).sqrMagnitude < num60)
					{
						num60 = (prebuildPool[num62].pos - lpos).sqrMagnitude;
					}
				}
				if (num60 < num59)
				{
					buildPreview2.condition = EBuildCondition.BattleBaseTooClose;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
				}
				else
				{
					buildPreview2.condition = EBuildCondition.Ok;
				}
				for (int num63 = 0; num63 < bpCursor; num63++)
				{
					if (num63 == k)
					{
						continue;
					}
					BuildPreview buildPreview5 = bpPool[num63];
					if (buildPreview5.desc.isBattleBase)
					{
						float num64 = lpos.x - buildPreview5.lpos.x;
						float num65 = lpos.y - buildPreview5.lpos.y;
						float num66 = lpos.z - buildPreview5.lpos.z;
						if (num64 * num64 + num65 * num65 + num66 * num66 < num59)
						{
							buildPreview2.condition = EBuildCondition.BattleBaseTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
					}
				}
			}
			if (buildPreview2.desc.isStation)
			{
				StationComponent[] stationPool = factory.transport.stationPool;
				int stationCursor = factory.transport.stationCursor;
				EntityData[] entityPool3 = factory.entityPool;
				float num67 = 225f;
				float num68 = 625f;
				float num69 = 841f;
				float num70 = 14297f;
				num67 = (buildPreview2.desc.isVeinCollector ? num68 : num67);
				num69 = (buildPreview2.desc.isCollectStation ? num70 : num69);
				for (int num71 = 1; num71 < stationCursor; num71++)
				{
					if (stationPool[num71] == null || stationPool[num71].id != num71 || (buildPreview2.desc.isVeinCollector && stationPool[num71].isVeinCollector))
					{
						continue;
					}
					float num72 = ((stationPool[num71].isStellar || buildPreview2.desc.isStellarStation) ? num69 : num67);
					if ((entityPool3[stationPool[num71].entityId].pos - lpos).sqrMagnitude < num72)
					{
						if (stationPool[num71].isVeinCollector)
						{
							buildPreview2.condition = EBuildCondition.MK2MinerTooClose;
						}
						else
						{
							buildPreview2.condition = EBuildCondition.TowerTooClose;
						}
						AddErrorMessage(buildPreview2.condition, buildPreview2);
					}
				}
				for (int num73 = 1; num73 < prebuildCursor; num73++)
				{
					if (prebuildPool[num73].id != num73)
					{
						continue;
					}
					ItemProto itemProto4 = LDB.items.Select(prebuildPool[num73].protoId);
					if (itemProto4 == null || !itemProto4.prefabDesc.isStation || (buildPreview2.desc.isVeinCollector && itemProto4.prefabDesc.isVeinCollector))
					{
						continue;
					}
					float num74 = ((itemProto4.prefabDesc.isStellarStation || buildPreview2.desc.isStellarStation) ? num69 : num67);
					float num75 = lpos.x - prebuildPool[num73].pos.x;
					float num76 = lpos.y - prebuildPool[num73].pos.y;
					float num77 = lpos.z - prebuildPool[num73].pos.z;
					if (num75 * num75 + num76 * num76 + num77 * num77 < num74)
					{
						if (itemProto4.prefabDesc.isVeinCollector)
						{
							buildPreview2.condition = EBuildCondition.MK2MinerTooClose;
						}
						else
						{
							buildPreview2.condition = EBuildCondition.TowerTooClose;
						}
						AddErrorMessage(buildPreview2.condition, buildPreview2);
					}
				}
				for (int num78 = 0; num78 < bpCursor; num78++)
				{
					if (num78 == k)
					{
						continue;
					}
					BuildPreview buildPreview6 = bpPool[num78];
					if (!buildPreview6.desc.isStation || (buildPreview2.desc.isVeinCollector && buildPreview6.desc.isVeinCollector))
					{
						continue;
					}
					float num79 = ((buildPreview6.desc.isStellarStation || buildPreview2.desc.isStellarStation) ? num69 : num67);
					float num80 = lpos.x - buildPreview6.lpos.x;
					float num81 = lpos.y - buildPreview6.lpos.y;
					float num82 = lpos.z - buildPreview6.lpos.z;
					if (num80 * num80 + num81 * num81 + num82 * num82 < num79)
					{
						if (buildPreview6.desc.isVeinCollector)
						{
							buildPreview2.condition = EBuildCondition.MK2MinerTooClose;
						}
						else
						{
							buildPreview2.condition = EBuildCondition.TowerTooClose;
						}
						AddErrorMessage(buildPreview2.condition, buildPreview2);
					}
				}
			}
			if (!buildPreview2.desc.isInserter)
			{
				float num83 = lpos.magnitude - planet.realRadius + buildPreview2.desc.cullingHeight;
				Vector3 ext = buildPreview2.desc.buildCollider.ext;
				float num84 = Mathf.Sqrt(ext.x * ext.x + ext.z * ext.z);
				float num85 = 7.2f + num84;
				Vector3 vector11 = lpos;
				if (buildPreview2.desc.isVeinCollector)
				{
					num85 = 14.6f;
					vector11 -= forward * 10f;
				}
				if (num83 > 4.9f && !buildPreview2.desc.isEjector)
				{
					EjectorComponent[] ejectorPool = factory.factorySystem.ejectorPool;
					int ejectorCursor = factory.factorySystem.ejectorCursor;
					EntityData[] entityPool4 = factory.entityPool;
					for (int num86 = 1; num86 < ejectorCursor; num86++)
					{
						if (ejectorPool[num86].id == num86 && (entityPool4[ejectorPool[num86].entityId].pos - vector11).sqrMagnitude < num85 * num85)
						{
							buildPreview2.condition = EBuildCondition.EjectorTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
							break;
						}
					}
					if (buildPreview2.condition != EBuildCondition.EjectorTooClose)
					{
						for (int num87 = 1; num87 < prebuildCursor; num87++)
						{
							if (prebuildPool[num87].id != num87)
							{
								continue;
							}
							ItemProto itemProto5 = LDB.items.Select(prebuildPool[num87].protoId);
							if (itemProto5 != null && itemProto5.prefabDesc.isEjector)
							{
								float num88 = vector11.x - prebuildPool[num87].pos.x;
								float num89 = vector11.y - prebuildPool[num87].pos.y;
								float num90 = vector11.z - prebuildPool[num87].pos.z;
								if (num88 * num88 + num89 * num89 + num90 * num90 < num85 * num85)
								{
									buildPreview2.condition = EBuildCondition.EjectorTooClose;
									AddErrorMessage(buildPreview2.condition, buildPreview2);
									break;
								}
							}
						}
					}
				}
				if (buildPreview2.condition != EBuildCondition.EjectorTooClose)
				{
					for (int num91 = 0; num91 < bpCursor; num91++)
					{
						if (num91 == k || !buildPreview2.desc.isEjector)
						{
							continue;
						}
						BuildPreview buildPreview7 = bpPool[num91];
						if (buildPreview7.desc.isEjector)
						{
							float num92 = lpos.x - buildPreview7.lpos.x;
							float num93 = lpos.y - buildPreview7.lpos.y;
							float num94 = lpos.z - buildPreview7.lpos.z;
							if (num92 * num92 + num93 * num93 + num94 * num94 < 112.36001f)
							{
								buildPreview2.condition = EBuildCondition.EjectorTooClose;
								AddErrorMessage(buildPreview2.condition, buildPreview2);
								break;
							}
						}
					}
				}
			}
			if (buildPreview2.desc.isEjector)
			{
				GetOverlappedObjectsNonAlloc(lpos, 20f, 14.5f);
				for (int num95 = 0; num95 < BuildTool._overlappedCount; num95++)
				{
					PrefabDesc prefabDesc5 = GetPrefabDesc(BuildTool._overlappedIds[num95]);
					Pose objectPose8 = GetObjectPose(BuildTool._overlappedIds[num95]);
					Vector3 position = objectPose8.position;
					if (position.magnitude - planet.realRadius + prefabDesc5.cullingHeight > 4.9f)
					{
						float num96 = lpos.x - position.x;
						float num97 = lpos.y - position.y;
						float num98 = lpos.z - position.z;
						if (prefabDesc5.isVeinCollector)
						{
							num96 += objectPose8.forward.x * 10f;
							num97 += objectPose8.forward.y * 10f;
							num98 += objectPose8.forward.z * 10f;
						}
						float num99 = num96 * num96 + num97 * num97 + num98 * num98;
						Vector3 ext2 = prefabDesc5.buildCollider.ext;
						float num100 = Mathf.Sqrt(ext2.x * ext2.x + ext2.z * ext2.z);
						float num101 = 7.2f + num100;
						if (prefabDesc5.isEjector)
						{
							num101 = 10.6f;
						}
						else if (prefabDesc5.isVeinCollector)
						{
							num101 = 14.6f;
						}
						if (num99 < num101 * num101)
						{
							buildPreview2.condition = EBuildCondition.BlockTooClose;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
					}
				}
			}
			if (flag2 && !buildPreview2.desc.isBelt && lpos.magnitude < planet.realRadius + 3f)
			{
				Vector3 ext3 = buildPreview2.desc.buildCollider.ext;
				float num102 = Mathf.Sqrt(ext3.x * ext3.x + ext3.z * ext3.z);
				if ((lpos - vector).magnitude - num102 < 3.7f)
				{
					buildPreview2.condition = EBuildCondition.Collide;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
			}
			if (buildPreview2.desc.turretType == ETurretType.Plasma || buildPreview2.desc.turretType == ETurretType.LocalPlasma)
			{
				DefenseSystem defenseSystem = factory.defenseSystem;
				EntityData[] entityPool5 = factory.entityPool;
				TurretComponent[] buffer2 = defenseSystem.turrets.buffer;
				int cursor3 = defenseSystem.turrets.cursor;
				ETurretType turretType = buildPreview2.desc.turretType;
				bool flag14 = false;
				for (int num103 = 1; num103 < cursor3; num103++)
				{
					if (buffer2[num103].id == num103)
					{
						ETurretType type = buffer2[num103].type;
						if (((turretType == ETurretType.Plasma && type == ETurretType.LocalPlasma) || (turretType == ETurretType.LocalPlasma && (type == ETurretType.Plasma || type == ETurretType.LocalPlasma))) && (lpos - entityPool5[buffer2[num103].entityId].pos).sqrMagnitude < 110.25f)
						{
							flag14 = true;
							break;
						}
					}
				}
				if (flag14)
				{
					buildPreview2.condition = EBuildCondition.PlasmaTooClose;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
				for (int num104 = 1; num104 < prebuildCursor; num104++)
				{
					if (prebuildPool[num104].id == num104)
					{
						int protoId = prebuildPool[num104].protoId;
						if (((turretType == ETurretType.Plasma && protoId == 3010) || (turretType == ETurretType.LocalPlasma && (protoId == 3004 || protoId == 3010))) && (lpos - prebuildPool[num104].pos).sqrMagnitude < 110.25f)
						{
							flag14 = true;
							break;
						}
					}
				}
				if (flag14)
				{
					buildPreview2.condition = EBuildCondition.PlasmaTooClose;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
				for (int num105 = 0; num105 < bpCursor; num105++)
				{
					if (num105 != k)
					{
						BuildPreview buildPreview8 = bpPool[num105];
						int iD = buildPreview8.item.ID;
						if (((turretType == ETurretType.Plasma && iD == 3010) || (turretType == ETurretType.LocalPlasma && (iD == 3004 || iD == 3010))) && (lpos - buildPreview8.lpos).sqrMagnitude < 110.25f)
						{
							flag14 = true;
							break;
						}
					}
				}
				if (flag14)
				{
					buildPreview2.condition = EBuildCondition.PlasmaTooClose;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
			}
			bool flag15 = false;
			if (buildPreview2.desc.geothermal)
			{
				Array.Clear(BuildTool._tmp_ids, 0, BuildTool._tmp_ids.Length);
				Vector3 vector12 = lpos;
				int ruinsInAreaNonAlloc = base.actionBuild.nearcdLogic.GetRuinsInAreaNonAlloc(vector12, 10f, BuildTool._tmp_ids);
				Vector3 vector13 = -up;
				RuinData[] ruinPool = factory.ruinPool;
				bool flag16 = false;
				int num106 = 0;
				float num107 = 0.5f;
				for (int num108 = 0; num108 < ruinsInAreaNonAlloc; num108++)
				{
					if (BuildTool._tmp_ids[num108] == 0 || ruinPool[BuildTool._tmp_ids[num108]].id != BuildTool._tmp_ids[num108] || ruinPool[BuildTool._tmp_ids[num108]].modelIndex != 406)
					{
						continue;
					}
					int id = ruinPool[BuildTool._tmp_ids[num108]].id;
					Vector3 pos2 = ruinPool[id].pos;
					PowerGeneratorComponent[] genPool2 = factory.powerSystem.genPool;
					int genCursor = factory.powerSystem.genCursor;
					for (int num109 = 1; num109 < genCursor; num109++)
					{
						ref PowerGeneratorComponent reference = ref genPool2[num109];
						if (reference.id == num109 && reference.geothermal && reference.baseRuinId == id)
						{
							flag16 = true;
							break;
						}
					}
					for (int num110 = 1; num110 < prebuildCursor; num110++)
					{
						ref PrebuildData reference2 = ref prebuildPool[num110];
						if (reference2.id == num110 && PlanetFactory.PrefabDescByModelIndex[reference2.modelIndex].geothermal && reference2.parameters[0] == id)
						{
							flag16 = true;
							break;
						}
					}
					if (!flag16)
					{
						pos2 = base.actionBuild.planetAux.Snap(pos2, onTerrain: true);
						Vector3 vector14 = pos2 - vector12;
						float num111 = Vector3.Dot(vector13, vector14);
						if ((vector14 - vector13 * num111).sqrMagnitude < num107)
						{
							num106 = id;
							buildPreview2.condition = EBuildCondition.Ok;
							flag15 = true;
							break;
						}
					}
				}
				if (buildPreview2.paramCount == 0)
				{
					buildPreview2.parameters = new int[1];
					buildPreview2.paramCount = 1;
				}
				if (buildPreview2.paramCount > 0)
				{
					buildPreview2.parameters[0] = num106;
				}
				Array.Clear(BuildTool._tmp_ids, 0, BuildTool._tmp_ids.Length);
			}
			if ((!buildPreview2.desc.multiLevel || buildPreview2.inputObjId == 0) && !buildPreview2.desc.isInserter && (buildPreview2.desc.addonType == EAddonType.None || buildPreview2.desc.isTurret) && !flag15)
			{
				bool flag17 = buildPreview2.desc.allowBuildInWater && (!buildPreview2.desc.needBuildInWaterTech || history.HasFeatureKey(1600000 + buildPreview2.item.ID));
				float landOffset = buildPreview2.desc.landOffset;
				if (flag17)
				{
					bool flag18 = false;
					int[] waterTypes = buildPreview2.desc.waterTypes;
					for (int num112 = 0; num112 < waterTypes.Length; num112++)
					{
						if (waterTypes[num112] == planet.waterItemId)
						{
							flag18 = true;
							break;
						}
					}
					if (planet.waterItemId == 0)
					{
						flag18 = true;
					}
					if (!flag18)
					{
						flag17 = false;
					}
				}
				RaycastHit hitInfo;
				if (buildPreview2.desc.multiLevel)
				{
					int num113 = 0;
					BuildPreview buildPreview9 = buildPreview2;
					BuildPreview buildPreview10 = buildPreview2;
					do
					{
						buildPreview10 = buildPreview10.input;
						if (buildPreview10 != null)
						{
							buildPreview9 = buildPreview10;
						}
					}
					while (buildPreview10 != null && num113++ < 200);
					if (buildPreview9 != null)
					{
						for (int num114 = 0; num114 < buildPreview9.desc.landPoints.Length; num114++)
						{
							Vector3 vector15 = buildPreview9.desc.landPoints[num114];
							vector15.y = 0f;
							Vector3 origin = lpos + lrot * vector15;
							Vector3 normalized = origin.normalized;
							origin += normalized * 3f;
							Vector3 direction = -normalized;
							float num115 = 0f;
							float num116 = 0f;
							if (flag4)
							{
								Vector3 vector16 = cursorTarget.normalized * planet.realRadius * 0.025f;
								origin -= vector16;
							}
							float num117 = landOffset + factory.planet.realRadius - buildPreview9.lpos.magnitude;
							if (Physics.Raycast(new Ray(origin, direction), out hitInfo, 18f, 8704, QueryTriggerInteraction.Collide))
							{
								if (!flag17)
								{
									num115 = hitInfo.distance;
									if (hitInfo.point.magnitude - factory.planet.realRadius < -0.5f - num117)
									{
										buildPreview2.condition = EBuildCondition.NeedGround;
										AddErrorMessage(buildPreview2.condition, buildPreview2);
										ComputeReform(buildPreview2);
										break;
									}
								}
								num116 = ((!Physics.Raycast(new Ray(origin, direction), out hitInfo, 5f, 16, QueryTriggerInteraction.Collide)) ? 1000f : hitInfo.distance);
								if (!flag17 && num115 - num116 > 0.27f + num117)
								{
									buildPreview9.condition = EBuildCondition.NeedGround;
									AddErrorMessage(buildPreview9.condition, buildPreview9);
									ComputeReform(buildPreview9);
									break;
								}
							}
							else if (buildPreview2.input == null)
							{
								buildPreview2.condition = (buildPreview9.condition = EBuildCondition.NeedGround);
								AddErrorMessage(buildPreview9.condition, buildPreview9);
							}
						}
					}
				}
				else
				{
					for (int num118 = 0; num118 < buildPreview2.desc.landPoints.Length; num118++)
					{
						Vector3 vector17 = buildPreview2.desc.landPoints[num118];
						vector17.y = 0f;
						Vector3 origin2 = lpos + lrot * vector17;
						Vector3 normalized2 = origin2.normalized;
						origin2 += normalized2 * 3f;
						Vector3 direction2 = -normalized2;
						float num119 = 0f;
						float num120 = 0f;
						if (flag4)
						{
							Vector3 vector18 = cursorTarget.normalized * planet.realRadius * 0.025f;
							origin2 -= vector18;
						}
						if (Physics.Raycast(new Ray(origin2, direction2), out hitInfo, 18f, 8704, QueryTriggerInteraction.Collide))
						{
							if (!flag17)
							{
								num119 = hitInfo.distance;
								if (hitInfo.point.magnitude - factory.planet.realRadius < -0.3f - landOffset)
								{
									buildPreview2.condition = EBuildCondition.NeedGround;
									AddErrorMessage(buildPreview2.condition, buildPreview2);
									ComputeReform(buildPreview2);
									break;
								}
							}
							num120 = ((!Physics.Raycast(new Ray(origin2, direction2), out hitInfo, 5f, 16, QueryTriggerInteraction.Collide)) ? 1000f : hitInfo.distance);
							if (!flag17 && num119 - num120 > 0.27f + landOffset)
							{
								buildPreview2.condition = EBuildCondition.NeedGround;
								AddErrorMessage(buildPreview2.condition, buildPreview2);
								ComputeReform(buildPreview2);
								break;
							}
						}
						else if (buildPreview2.input == null)
						{
							buildPreview2.condition = EBuildCondition.NeedGround;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
					}
				}
				for (int num121 = 0; num121 < buildPreview2.desc.waterPoints.Length; num121++)
				{
					bool flag19 = false;
					for (int num122 = 0; num122 < buildPreview2.desc.waterTypes.Length; num122++)
					{
						if (factory.planet.waterItemId == buildPreview2.desc.waterTypes[num122])
						{
							flag19 = true;
							break;
						}
					}
					if (!flag19)
					{
						if (buildPreview2.desc.geothermal)
						{
							buildPreview2.condition = EBuildCondition.NeedGeothermalResource;
						}
						else
						{
							buildPreview2.condition = EBuildCondition.NeedWater;
						}
						AddErrorMessage(buildPreview2.condition, buildPreview2);
						continue;
					}
					Vector3 vector19 = buildPreview2.desc.waterPoints[num121];
					vector19.y = planet.waterHeight;
					Vector3 origin3 = lpos + lrot * vector19;
					Vector3 normalized3 = origin3.normalized;
					origin3 += normalized3 * 3f;
					Vector3 direction3 = -normalized3;
					float num123 = 0f;
					float num124 = 0f;
					num123 = ((!Physics.Raycast(new Ray(origin3, direction3), out hitInfo, 5f, 8704, QueryTriggerInteraction.Collide)) ? 1000f : hitInfo.distance);
					if (Physics.Raycast(new Ray(origin3, direction3), out hitInfo, 5f, 16, QueryTriggerInteraction.Collide))
					{
						num124 = hitInfo.distance;
						if (num123 - num124 <= 0.27f)
						{
							if (buildPreview2.desc.geothermal)
							{
								buildPreview2.condition = EBuildCondition.NeedGeothermalResource;
							}
							else
							{
								buildPreview2.condition = EBuildCondition.NeedWater;
							}
							AddErrorMessage(buildPreview2.condition, buildPreview2);
						}
					}
					else
					{
						if (buildPreview2.desc.geothermal)
						{
							buildPreview2.condition = EBuildCondition.NeedGeothermalResource;
						}
						else
						{
							buildPreview2.condition = EBuildCondition.NeedWater;
						}
						AddErrorMessage(buildPreview2.condition, buildPreview2);
					}
				}
			}
			if (buildPreview2.desc.addonType != EAddonType.None && buildPreview2.desc.addonType == EAddonType.Storage)
			{
				if (buildPreview2.input != null && buildPreview2.desc.isDispenser && buildPreview2.input.desc.isBattleBase)
				{
					buildPreview2.condition = EBuildCondition.NeedAddonStorage;
					AddErrorMessage(buildPreview2.condition, buildPreview2);
					continue;
				}
				if (buildPreview2.input == null && buildPreview2.output == null)
				{
					Array.Clear(BuildTool._tmp_ids, 0, BuildTool._tmp_ids.Length);
					if (buildPreview2.desc.isDispenser)
					{
						int entitiesInAreaNonAlloc = base.actionBuild.nearcdLogic.GetEntitiesInAreaNonAlloc(lpos, 7f, ref BuildTool._tmp_ids);
						EntityData[] entityPool6 = factory.entityPool;
						bool flag20 = false;
						int inputObjId = 0;
						for (int num125 = 0; num125 < entitiesInAreaNonAlloc; num125++)
						{
							int num126 = BuildTool._tmp_ids[num125];
							if (num126 == 0 || entityPool6[num126].storageId == 0)
							{
								continue;
							}
							ItemProto itemProto6 = GetItemProto(num126);
							if (itemProto6 != null && !(Quaternion.Angle(entityPool6[num126].rot, lrot) > 0.01f))
							{
								float num127 = itemProto6.prefabDesc.colliders[0].pos.y + itemProto6.prefabDesc.colliders[0].ext.y;
								if (!(((entityPool6[num126].pos.magnitude + num127) * entityPool6[num126].pos.normalized - lpos).sqrMagnitude > 0.0001f))
								{
									flag20 = true;
									inputObjId = num126;
									break;
								}
							}
						}
						if (!flag20)
						{
							buildPreview2.condition = EBuildCondition.BlueprintNeedAddonTheCorrectPosition;
							AddErrorMessage(buildPreview2.condition, buildPreview2);
							continue;
						}
						buildPreview2.inputObjId = inputObjId;
						buildPreview2.inputFromSlot = 13;
						buildPreview2.inputToSlot = 0;
					}
					Array.Clear(BuildTool._tmp_ids, 0, BuildTool._tmp_ids.Length);
				}
			}
			if (!buildPreview2.desc.isInserter || buildPreview2.condition != EBuildCondition.Ok)
			{
				continue;
			}
			bool flag21 = ObjectIsBelt(buildPreview2.inputObjId) || (buildPreview2.input != null && buildPreview2.input.desc.isBelt);
			bool flag22 = ObjectIsBelt(buildPreview2.outputObjId) || (buildPreview2.output != null && buildPreview2.output.desc.isBelt);
			Vector3 zero = Vector3.zero;
			Vector3 vector20 = ((buildPreview2.output == null) ? GetObjectPose(buildPreview2.outputObjId).position : buildPreview2.output.lpos);
			Vector3 vector21 = ((buildPreview2.input == null) ? GetObjectPose(buildPreview2.inputObjId).position : buildPreview2.input.lpos);
			zero = ((flag21 && !flag22) ? vector20 : ((!(!flag21 && flag22)) ? ((vector20 + vector21) * 0.5f) : vector21));
			float num128 = base.actionBuild.planetAux.mainGrid.CalcSegmentsAcross(zero, buildPreview2.lpos, buildPreview2.lpos2);
			float num129 = num128;
			float num130 = Mathf.Abs(lpos.magnitude - lpos2.magnitude) / 0.2f;
			float magnitude = forward2.magnitude;
			float num131 = 5.5f;
			float num132 = 0.6f;
			float num133 = 3.499f;
			float num134 = 0.88f;
			if (flag21 && flag22)
			{
				num132 = 0.4f;
				num131 = 5f;
				num133 = 3.2f;
				num134 = 0.8f;
			}
			else if (!flag21 && !flag22)
			{
				num132 = 0.9f;
				num131 = 7.5f;
				num133 = 3.799f;
				num134 = 1.451f;
				num129 -= 0.3f;
			}
			if (magnitude > num131)
			{
				buildPreview2.condition = EBuildCondition.TooFar;
				AddErrorMessage(buildPreview2.condition, buildPreview2);
				continue;
			}
			if (magnitude < num132)
			{
				buildPreview2.condition = EBuildCondition.TooClose;
				AddErrorMessage(buildPreview2.condition, buildPreview2);
				continue;
			}
			if (num128 > num133)
			{
				buildPreview2.condition = EBuildCondition.TooFar;
				AddErrorMessage(buildPreview2.condition, buildPreview2);
				continue;
			}
			if (Mathf.Sqrt(num128 * num128 + num130 * num130) < num134)
			{
				buildPreview2.condition = EBuildCondition.TooClose;
				AddErrorMessage(buildPreview2.condition, buildPreview2);
				continue;
			}
			int oneParameter = Mathf.RoundToInt(Mathf.Clamp(num129, 1f, 3f));
			buildPreview2.SetOneParameter(oneParameter);
			if (Quaternion.Angle(buildPreview2.lrot, buildPreview2.lrot2) > 30f)
			{
				buildPreview2.condition = EBuildCondition.TooSkew;
				AddErrorMessage(buildPreview2.condition, buildPreview2);
				continue;
			}
			Vector3 normalized4 = (buildPreview2.lpos2 - buildPreview2.lpos).normalized;
			float f = Mathf.Abs(Vector3.Dot(normalized4, buildPreview2.lrot.Forward()));
			float f2 = Mathf.Abs(Vector3.Dot(normalized4, buildPreview2.lrot2.Forward()));
			float num135 = Mathf.Acos(f) / MathF.PI * 180f;
			float num136 = Mathf.Acos(f2) / MathF.PI * 180f;
			if (num135 > 24f || num136 > 24f)
			{
				buildPreview2.condition = EBuildCondition.TooSkew;
				AddErrorMessage(buildPreview2.condition, buildPreview2);
				continue;
			}
			float num137 = planet.realRadius - 0.1f;
			num137 *= num137;
			if ((lpos + lrot * Vector3.up).sqrMagnitude < num137 && (lpos2 + lrot2 * Vector3.up).sqrMagnitude < num137)
			{
				buildPreview2.condition = EBuildCondition.MayBeBuried;
				AddErrorMessage(buildPreview2.condition, buildPreview2);
			}
		}
		for (int num138 = 0; num138 < bpCursor; num138++)
		{
			BuildPreview buildPreview11 = bpPool[num138];
			if (buildPreview11.desc.addonType == EAddonType.Belt && !buildPreview11.desc.isTurret && buildPreview11.condition == EBuildCondition.Ok && buildPreview11.addonbp == null && buildPreview11.addonObjId == 0)
			{
				for (int num139 = 0; num139 < buildPreview11.desc.landPoints.Length; num139++)
				{
					Vector3 vector22 = buildPreview11.desc.landPoints[num139];
					vector22.y = 0f;
					Vector3 origin4 = buildPreview11.lpos + buildPreview11.lrot * vector22;
					Vector3 normalized5 = origin4.normalized;
					origin4 += normalized5 * 3f;
					Vector3 direction4 = -normalized5;
					float num140 = 0f;
					float num141 = 0f;
					if (Physics.Raycast(new Ray(origin4, direction4), out var hitInfo2, 100f, 8704, QueryTriggerInteraction.Collide))
					{
						num140 = hitInfo2.distance;
						if (hitInfo2.point.magnitude - factory.planet.realRadius < -0.3f)
						{
							buildPreview11.condition = EBuildCondition.NeedGround;
							AddErrorMessage(buildPreview11.condition, buildPreview11);
							ComputeReform(buildPreview11);
							break;
						}
					}
					num141 = ((!Physics.Raycast(new Ray(origin4, direction4), out hitInfo2, 100f, 16, QueryTriggerInteraction.Collide)) ? 1000f : hitInfo2.distance);
					if (num140 - num141 > 0.27f)
					{
						buildPreview11.condition = EBuildCondition.NeedGround;
						AddErrorMessage(buildPreview11.condition, buildPreview11);
						ComputeReform(buildPreview11);
						break;
					}
				}
				continue;
			}
			if (buildPreview11.desc.isBelt && buildPreview11.output != null && buildPreview11.output.desc.isBelt)
			{
				buildPreview11.output.input = buildPreview11;
			}
			if (buildPreview11.desc.isSplitter && buildPreview11.input != null && buildPreview11.input.desc.isSplitter)
			{
				buildPreview11.input.output = buildPreview11;
			}
			if (!buildPreview11.desc.isInserter || buildPreview11.condition != EBuildCondition.Collide)
			{
				continue;
			}
			if ((buildPreview11.input != null && buildPreview11.input.coverObjId != 0) || (buildPreview11.output != null && buildPreview11.output.coverObjId != 0))
			{
				Vector3 lpos3 = buildPreview11.lpos;
				Quaternion lrot3 = buildPreview11.lrot;
				Vector3 lpos4 = buildPreview11.lpos2;
				Quaternion lrot4 = buildPreview11.lrot2;
				Pose pose3 = new Pose(buildPreview11.lpos, buildPreview11.lrot);
				Pose pose4 = new Pose(buildPreview11.lpos2, buildPreview11.lrot2);
				_ = pose3.forward;
				_ = pose4.forward;
				_ = pose3.up;
				Vector3 vector23 = Vector3.Lerp(lpos3, lpos4, 0.5f);
				Vector3 forward3 = lpos4 - lpos3;
				if (forward3.sqrMagnitude < 0.0001f)
				{
					forward3 = Maths.SphericalRotation(lpos3, 0f).Forward();
				}
				Quaternion quaternion2 = Quaternion.LookRotation(forward3, (lrot3 * Vector3.up + lrot4 * Vector3.up).normalized);
				ColliderData[] buildColliders2 = buildPreview11.desc.buildColliders;
				bool flag23 = false;
				for (int num142 = 0; num142 < buildColliders2.Length; num142++)
				{
					ColliderData colliderData4 = buildPreview11.desc.buildColliders[num142];
					colliderData4.ext = new Vector3(colliderData4.ext.x, colliderData4.ext.y, Vector3.Distance(lpos4, lpos3) * 0.5f + colliderData4.ext.z - 0.5f);
					if (ObjectIsBelt(buildPreview11.inputObjId) || (buildPreview11.input != null && buildPreview11.input.desc.isBelt))
					{
						colliderData4.pos.z -= 0.35f;
						colliderData4.ext.z += 0.35f;
					}
					else if (buildPreview11.inputObjId == 0 && buildPreview11.input == null)
					{
						colliderData4.pos.z -= 0.35f;
						colliderData4.ext.z += 0.35f;
					}
					if (ObjectIsBelt(buildPreview11.outputObjId) || (buildPreview11.output != null && buildPreview11.output.desc.isBelt))
					{
						colliderData4.pos.z += 0.35f;
						colliderData4.ext.z += 0.35f;
					}
					else if (buildPreview11.outputObjId == 0 && buildPreview11.output == null)
					{
						colliderData4.pos.z += 0.35f;
						colliderData4.ext.z += 0.35f;
					}
					if (colliderData4.ext.z < 0.1f)
					{
						colliderData4.ext.z = 0.1f;
					}
					colliderData4.pos = vector23 + quaternion2 * colliderData4.pos;
					colliderData4.q = quaternion2 * colliderData4.q;
					colliderData4.DebugDraw();
					int mask2 = 395264;
					if (buildPreview11.desc.veinMiner || buildPreview11.desc.oilMiner)
					{
						mask2 = 393216;
					}
					Array.Clear(BuildTool._tmp_cols, 0, BuildTool._tmp_cols.Length);
					int num143 = Physics.OverlapBoxNonAlloc(colliderData4.pos, colliderData4.ext, BuildTool._tmp_cols, colliderData4.q, mask2, QueryTriggerInteraction.Collide);
					if (num143 <= 0)
					{
						continue;
					}
					PlanetPhysics physics2 = base.player.planetData.physics;
					for (int num144 = 0; num144 < num143 && buildPreview11.coverObjId == 0; num144++)
					{
						ColliderData cd2;
						bool colliderData5 = physics2.GetColliderData(BuildTool._tmp_cols[num144], out cd2);
						int num145 = 0;
						if (colliderData5 && cd2.isForBuild)
						{
							if (cd2.objType == EObjectType.None)
							{
								num145 = cd2.objId;
							}
							else if (cd2.objType == EObjectType.Prebuild)
							{
								num145 = -cd2.objId;
							}
						}
						Collider collider2 = BuildTool._tmp_cols[num144];
						if (collider2.gameObject.layer == 18)
						{
							BuildPreviewModel component2 = collider2.GetComponent<BuildPreviewModel>();
							if ((component2 != null && component2.index == buildPreview11.previewIndex) || (buildPreview11.desc.isInserter && !component2.buildPreview.desc.isInserter) || (!buildPreview11.desc.isInserter && component2.buildPreview.desc.isInserter))
							{
								continue;
							}
						}
						else if (buildPreview11.desc.isInserter && num145 != 0 && (num145 == buildPreview11.inputObjId || num145 == buildPreview11.outputObjId || (buildPreview11.input != null && buildPreview11.input.objId == num145) || (buildPreview11.output != null && buildPreview11.output.objId == num145) || (buildPreview11.input != null && buildPreview11.input.coverObjId == num145) || (buildPreview11.output != null && buildPreview11.output.coverObjId == num145)))
						{
							continue;
						}
						flag23 = true;
					}
				}
				if (!flag23)
				{
					buildPreview11.condition = EBuildCondition.Ok;
					bool num146 = buildPreview11.input == null;
					bool flag24 = buildPreview11.output == null;
					if (num146)
					{
						buildPreview11.inputObjId = 0;
						MatchInserter(buildPreview11);
					}
					if (flag24)
					{
						buildPreview11.outputObjId = 0;
						MatchInserter(buildPreview11);
					}
				}
			}
			AddErrorMessage(buildPreview11.condition, buildPreview11);
		}
		for (int num147 = 0; num147 < bpCursor; num147++)
		{
			BuildPreview buildPreview12 = bpPool[num147];
			if (buildPreview12.desc.multiLevel && buildPreview12.inputFromSlot == 15)
			{
				BuildPreview input = buildPreview12.input;
				bool flag25 = true;
				EBuildCondition condition = EBuildCondition.Ok;
				int num148 = 256;
				while (input != null)
				{
					condition = input.condition;
					if (input.condition != EBuildCondition.Ok && input.condition != EBuildCondition.NotEnoughItem)
					{
						flag25 = false;
						break;
					}
					input = input.input;
					if (num148-- == 0)
					{
						Assert.CannotBeReached();
						break;
					}
				}
				if (!flag25)
				{
					buildPreview12.condition = condition;
					AddErrorMessage(buildPreview12.condition, buildPreview12);
					continue;
				}
			}
			if (!buildPreview12.desc.isBelt)
			{
				continue;
			}
			if (buildPreview12.condition == EBuildCondition.Ok && buildPreview12.coverObjId != 0 && buildPreview12.output != null && buildPreview12.output.desc.isBelt && buildPreview12.output.coverObjId != 0)
			{
				factory.ReadObjectConn(buildPreview12.output.coverObjId, 0, out var _, out var otherObjId2, out var _);
				if (otherObjId2 != 0 && otherObjId2 == buildPreview12.coverObjId)
				{
					buildPreview12.condition = EBuildCondition.Collide;
					AddErrorMessage(buildPreview12.condition, buildPreview12);
					continue;
				}
			}
			ColliderData[] buildColliders3 = buildPreview12.desc.buildColliders;
			bool flag26 = false;
			BuildPreview buildPreview13 = null;
			if (buildPreview12.condition != EBuildCondition.Collide)
			{
				for (int num149 = 0; num149 < buildColliders3.Length; num149++)
				{
					bool flag27 = buildPreview12.input != null && buildPreview12.input.desc.isBelt;
					bool flag28 = buildPreview12.output != null && buildPreview12.output.desc.isBelt;
					Vector3 vector24 = buildPreview12.lpos.normalized * 0.2f;
					Vector3 lpos5 = buildPreview12.lpos;
					Vector3 vector25 = (flag27 ? buildPreview12.input.lpos : lpos5);
					Vector3 vector26 = (flag28 ? buildPreview12.output.lpos : lpos5);
					vector25 = (vector25 - lpos5) * 0.65f + lpos5;
					vector26 = (vector26 - lpos5) * 0.65f + lpos5;
					Vector3 vector27 = vector26 - vector25;
					vector25 += (flag27 ? (vector27 * 0.45f) : Vector3.zero);
					vector26 -= (flag28 ? (vector27 * 0.45f) : Vector3.zero);
					float magnitude2 = lpos5.magnitude;
					vector25 = vector25.normalized * magnitude2;
					vector26 = vector26.normalized * magnitude2;
					float radius = 0.23f;
					lpos5 += vector24;
					vector25 += vector24;
					vector26 += vector24;
					int num150 = 0;
					Array.Clear(BuildTool._tmp_cols, 0, BuildTool._tmp_cols.Length);
					if (!flag27 || !flag28)
					{
						num150 = Physics.OverlapSphereNonAlloc(lpos5, radius, BuildTool._tmp_cols, 395264, QueryTriggerInteraction.Collide);
					}
					else if (flag28 || flag27)
					{
						num150 = Physics.OverlapCapsuleNonAlloc(vector25, vector26, radius, BuildTool._tmp_cols, 395264, QueryTriggerInteraction.Collide);
					}
					if (num150 > 0)
					{
						PlanetPhysics physics3 = base.player.planetData.physics;
						for (int num151 = 0; num151 < num150; num151++)
						{
							ColliderData cd3;
							bool colliderData6 = physics3.GetColliderData(BuildTool._tmp_cols[num151], out cd3);
							int num152 = 0;
							if (colliderData6 && cd3.isForBuild)
							{
								if (cd3.objType == EObjectType.None)
								{
									num152 = cd3.objId;
								}
								else if (cd3.objType == EObjectType.Prebuild)
								{
									num152 = -cd3.objId;
								}
							}
							Collider collider3 = BuildTool._tmp_cols[num151];
							if (collider3.gameObject.layer == 18)
							{
								BuildPreviewModel component3 = collider3.GetComponent<BuildPreviewModel>();
								if (component3 != null && component3.index == buildPreview12.previewIndex)
								{
									continue;
								}
							}
							if (num152 != 0)
							{
								PrefabDesc prefabDesc6 = GetPrefabDesc(num152);
								factory.ReadObjectConn(num152, 0, out var _, out var otherObjId3, out var _);
								if (prefabDesc6.isBelt && buildPreview12.output != null && otherObjId3 != 0)
								{
									buildPreview12.condition = EBuildCondition.Collide;
									break;
								}
							}
						}
					}
					if (buildPreview12.condition == EBuildCondition.Collide)
					{
						break;
					}
				}
				if (buildPreview12.condition != EBuildCondition.Collide)
				{
					continue;
				}
				AddErrorMessage(buildPreview12.condition, buildPreview12);
			}
			for (int num153 = 0; num153 < buildColliders3.Length; num153++)
			{
				bool flag29 = buildPreview12.input != null && buildPreview12.input.desc.isBelt;
				bool flag30 = buildPreview12.output != null && buildPreview12.output.desc.isBelt;
				Vector3 vector28 = buildPreview12.lpos.normalized * 0.2f;
				Vector3 lpos6 = buildPreview12.lpos;
				Vector3 vector29 = (flag29 ? buildPreview12.input.lpos : lpos6);
				Vector3 vector30 = (flag30 ? buildPreview12.output.lpos : lpos6);
				vector29 = (vector29 - lpos6) * 0.65f + lpos6;
				vector30 = (vector30 - lpos6) * 0.65f + lpos6;
				Vector3 vector31 = vector30 - vector29;
				vector29 += (flag29 ? (vector31 * 0.45f) : Vector3.zero);
				vector30 -= (flag30 ? (vector31 * 0.45f) : Vector3.zero);
				float magnitude3 = lpos6.magnitude;
				vector29 = vector29.normalized * magnitude3;
				vector30 = vector30.normalized * magnitude3;
				float radius2 = 0.23f;
				lpos6 += vector28;
				vector29 += vector28;
				vector30 += vector28;
				int num154 = 0;
				Array.Clear(BuildTool._tmp_cols, 0, BuildTool._tmp_cols.Length);
				if (!flag29 || !flag30)
				{
					num154 = Physics.OverlapSphereNonAlloc(lpos6, radius2, BuildTool._tmp_cols, 395264, QueryTriggerInteraction.Collide);
				}
				else if (flag30 || flag29)
				{
					num154 = Physics.OverlapCapsuleNonAlloc(vector29, vector30, radius2, BuildTool._tmp_cols, 395264, QueryTriggerInteraction.Collide);
				}
				if (num154 > 0)
				{
					PlanetPhysics physics4 = base.player.planetData.physics;
					for (int num155 = 0; num155 < num154; num155++)
					{
						if (physics4.GetColliderData(BuildTool._tmp_cols[num155], out var cd4) && cd4.isForBuild)
						{
							if (cd4.objType == EObjectType.None)
							{
								_ = cd4.objId;
							}
							else if (cd4.objType == EObjectType.Prebuild)
							{
								_ = cd4.objId;
							}
						}
						Collider collider4 = BuildTool._tmp_cols[num155];
						if (collider4.gameObject.layer == 18)
						{
							BuildPreviewModel component4 = collider4.GetComponent<BuildPreviewModel>();
							if ((component4 != null && component4.index == buildPreview12.previewIndex) || (buildPreview12.desc.isInserter && !component4.buildPreview.desc.isInserter) || (!buildPreview12.desc.isInserter && component4.buildPreview.desc.isInserter))
							{
								continue;
							}
							if (component4 != null && !component4.buildPreview.desc.isBelt)
							{
								buildPreview13 = component4.buildPreview;
								int num156 = ((buildPreview13.previewIndex == -1) ? (-2) : buildPreview13.previewIndex);
								int num157 = ((buildPreview13.desc.isSplitter && buildPreview13.output != null) ? buildPreview13.output.previewIndex : (-2));
								int num158 = ((buildPreview13.desc.isSplitter && buildPreview13.input != null) ? buildPreview13.input.previewIndex : (-2));
								if ((buildPreview12.output != null && (buildPreview12.output.previewIndex == num156 || buildPreview12.output.previewIndex == num157 || buildPreview12.output.previewIndex == num158)) || (buildPreview12.output != null && buildPreview12.output.desc.isBelt && buildPreview12.output.output != null && (buildPreview12.output.output.previewIndex == num156 || buildPreview12.output.output.previewIndex == num157 || buildPreview12.output.output.previewIndex == num158)) || (buildPreview12.output != null && buildPreview12.output.desc.isBelt && buildPreview12.output.output != null && buildPreview12.output.output.desc.isBelt && buildPreview12.output.output.output != null && buildPreview12.output.output.output.previewIndex == num156) || (buildPreview12.input != null && (buildPreview12.input.previewIndex == num156 || buildPreview12.input.previewIndex == num157 || buildPreview12.input.previewIndex == num158)) || (buildPreview12.input != null && buildPreview12.input.desc.isBelt && buildPreview12.input.input != null && (buildPreview12.input.input.previewIndex == num156 || buildPreview12.input.input.previewIndex == num157 || buildPreview12.input.input.previewIndex == num158)) || (buildPreview12.input != null && buildPreview12.input.desc.isBelt && buildPreview12.input.input != null && buildPreview12.input.input.desc.isBelt && buildPreview12.input.input.input != null && buildPreview12.input.input.input.previewIndex == num156))
								{
									continue;
								}
							}
							if (component4 != null && component4.buildPreview.desc.addonType == EAddonType.Belt)
							{
								Pose pose5 = new Pose(component4.buildPreview.lpos, component4.buildPreview.lrot);
								bool flag31 = true;
								PrefabDesc desc = component4.buildPreview.desc;
								Pose[] addonAreaColPoses4 = component4.buildPreview.desc.addonAreaColPoses;
								Vector3[] addonAreaSize4 = component4.buildPreview.desc.addonAreaSize;
								for (int num159 = 0; num159 < desc.addonAreaColPoses.Length; num159++)
								{
									Vector3 vector32 = pose5.position + pose5.rotation * desc.addonAreaPoses[num159].position;
									_ = pose5.rotation * desc.addonAreaPoses[num159].rotation;
									Vector3 lineStart3 = pose5.position + pose5.rotation * (addonAreaColPoses4[num159].position + addonAreaColPoses4[num159].forward * addonAreaSize4[num159].z * 2.5f);
									Vector3 lineEnd3 = pose5.position + pose5.rotation * (addonAreaColPoses4[num159].position - addonAreaColPoses4[num159].forward * addonAreaSize4[num159].z * 2.5f);
									float num160 = Maths.DistancePointLine(lpos6, lineStart3, lineEnd3);
									if (Mathf.Pow((lpos6 - vector32).sqrMagnitude + num160 * num160, 0.5f) < addonAreaSize4[num159].z)
									{
										flag31 = false;
									}
								}
								if (flag31)
								{
									continue;
								}
							}
						}
						flag26 = true;
					}
				}
				else
				{
					float num161 = planet.data.QueryModifiedHeight(buildPreview12.lpos) - (planet.realRadius + 0.2f);
					if (num161 < 0f)
					{
						num161 = 0f;
					}
					if (Physics.OverlapSphereNonAlloc(buildPreview12.lpos + buildPreview12.lpos.normalized * (num161 + 0.4f), 0.5f, BuildTool._tmp_cols, 2048, QueryTriggerInteraction.Collide) == 0)
					{
						buildPreview12.condition = EBuildCondition.Ok;
					}
				}
			}
			if (flag26)
			{
				if (buildPreview12.output != null && !buildPreview12.output.desc.isBelt && buildPreview12.output.condition == EBuildCondition.Ok)
				{
					buildPreview12.condition = ((buildPreview12.output.condition != EBuildCondition.NotEnoughItem) ? buildPreview12.output.condition : EBuildCondition.Ok);
				}
				if (buildPreview12.input != null && !buildPreview12.input.desc.isBelt && buildPreview12.input.condition == EBuildCondition.Ok)
				{
					buildPreview12.condition = ((buildPreview12.input.condition != EBuildCondition.NotEnoughItem) ? buildPreview12.input.condition : EBuildCondition.Ok);
				}
			}
			if (!flag26)
			{
				if (buildPreview13 != null)
				{
					buildPreview12.condition = ((buildPreview13.condition != EBuildCondition.NotEnoughItem) ? buildPreview13.condition : EBuildCondition.Ok);
				}
				else
				{
					buildPreview12.condition = EBuildCondition.Ok;
				}
			}
			AddErrorMessage(buildPreview12.condition, buildPreview12);
		}
		for (int num162 = 0; num162 < bpCursor; num162++)
		{
			BuildPreview buildPreview14 = bpPool[num162];
			if (!buildPreview14.desc.isBelt || buildPreview14.output == null || buildPreview14.output.coverObjId == 0)
			{
				continue;
			}
			bool isOutput4;
			int otherObjId4;
			int otherSlot4;
			if (buildPreview14.coverObjId == 0)
			{
				for (int num163 = 1; num163 < 4; num163++)
				{
					factory.ReadObjectConn(buildPreview14.output.coverObjId, num163, out isOutput4, out otherObjId4, out otherSlot4);
					if (otherObjId4 == 0)
					{
						buildPreview14.outputToSlot = num163;
						factory.WriteObjectConn(buildPreview14.output.coverObjId, num163, !isOutput4, buildPreview14.output.coverObjId, num163);
						break;
					}
					if (num163 == 3)
					{
						buildPreview14.output = null;
						buildPreview14.outputToSlot = 0;
					}
				}
				continue;
			}
			factory.ReadObjectConn(buildPreview14.coverObjId, 0, out isOutput4, out otherObjId4, out otherSlot4);
			if (otherObjId4 != 0)
			{
				buildPreview14.outputToSlot = otherSlot4;
				continue;
			}
			for (int num164 = 1; num164 < 4; num164++)
			{
				factory.ReadObjectConn(buildPreview14.output.coverObjId, num164, out isOutput4, out otherObjId4, out otherSlot4);
				if (otherObjId4 == 0)
				{
					buildPreview14.outputToSlot = num164;
					factory.WriteObjectConn(buildPreview14.output.coverObjId, num164, !isOutput4, buildPreview14.output.coverObjId, num164);
					break;
				}
				if (num164 == 3)
				{
					buildPreview14.output = null;
					buildPreview14.outputToSlot = 0;
				}
			}
		}
		for (int num165 = 0; num165 < bpCursor; num165++)
		{
			BuildPreview buildPreview15 = bpPool[num165];
			if (!buildPreview15.desc.isBelt)
			{
				continue;
			}
			if (buildPreview15.output != null)
			{
				if (buildPreview15.output.desc.isBelt)
				{
					EBuildCondition condition2 = buildPreview15.output.condition;
					if (buildPreview15.condition == EBuildCondition.Ok && condition2 != EBuildCondition.Ok && condition2 != EBuildCondition.NotEnoughItem && condition2 != EBuildCondition.ConnWithErrorBuilding && condition2 != EBuildCondition.BlueprintBPOverlap)
					{
						buildPreview15.condition = EBuildCondition.ConnWithErrorBuilding;
						AddErrorMessage(buildPreview15.condition, buildPreview15);
					}
					else if (condition2 == EBuildCondition.Ok && buildPreview15.condition != EBuildCondition.Ok && buildPreview15.condition != EBuildCondition.NotEnoughItem && buildPreview15.condition != EBuildCondition.ConnWithErrorBuilding && buildPreview15.condition != EBuildCondition.BlueprintBPOverlap)
					{
						buildPreview15.output.condition = EBuildCondition.ConnWithErrorBuilding;
						AddErrorMessage(buildPreview15.output.condition, buildPreview15.output);
					}
				}
				else if (buildPreview15.condition == EBuildCondition.Ok && buildPreview15.input != null && buildPreview15.input.input != null && buildPreview15.input.input.desc.isBelt)
				{
					EBuildCondition condition3 = buildPreview15.input.input.condition;
					if (condition3 != EBuildCondition.Ok && condition3 != EBuildCondition.NotEnoughItem && condition3 != EBuildCondition.ConnWithErrorBuilding && condition3 != EBuildCondition.BlueprintBPOverlap)
					{
						buildPreview15.condition = EBuildCondition.ConnWithErrorBuilding;
						AddErrorMessage(buildPreview15.condition, buildPreview15);
					}
				}
			}
			if (buildPreview15.condition == EBuildCondition.Ok && buildPreview15.input != null && !buildPreview15.input.desc.isBelt && buildPreview15.output != null && buildPreview15.output.output != null && buildPreview15.output.output.desc.isBelt)
			{
				EBuildCondition condition4 = buildPreview15.output.output.condition;
				if (condition4 != EBuildCondition.Ok && condition4 != EBuildCondition.NotEnoughItem && condition4 != EBuildCondition.ConnWithErrorBuilding && condition4 != EBuildCondition.BlueprintBPOverlap)
				{
					buildPreview15.condition = EBuildCondition.ConnWithErrorBuilding;
					AddErrorMessage(buildPreview15.condition, buildPreview15);
				}
			}
		}
		bool flag32 = true;
		for (int num166 = 0; num166 < bpCursor; num166++)
		{
			BuildPreview buildPreview16 = bpPool[num166];
			if (buildPreview16.desc.isBelt)
			{
				if (buildPreview16.input != null && buildPreview16.input.desc.isBelt)
				{
					buildPreview16.input = null;
				}
				if (buildPreview16.output != null && buildPreview16.output.coverObjId != 0)
				{
					factory.ReadObjectConn(buildPreview16.output.coverObjId, buildPreview16.outputToSlot, out var _, out var otherObjId5, out var _);
					if (otherObjId5 == buildPreview16.output.coverObjId)
					{
						factory.ClearObjectConn(buildPreview16.output.coverObjId, buildPreview16.outputToSlot);
					}
				}
			}
			else if (buildPreview16.desc.isInserter && buildPreview16.condition == EBuildCondition.Ok && ((buildPreview16.input != null && buildPreview16.input.condition != EBuildCondition.Ok && buildPreview16.input.condition != EBuildCondition.NotEnoughItem) || (buildPreview16.output != null && buildPreview16.output.condition != EBuildCondition.Ok && buildPreview16.output.condition != EBuildCondition.NotEnoughItem)))
			{
				buildPreview16.condition = EBuildCondition.ConnWithErrorBuilding;
				AddErrorMessage(buildPreview16.condition, buildPreview16);
			}
			if (buildPreview16.bpgpuiModelId > 0 && buildPreview16.condition != EBuildCondition.Ok && buildPreview16.condition != EBuildCondition.NeedConn && buildPreview16.condition != EBuildCondition.NotEnoughItem)
			{
				flag32 = false;
				base.actionBuild.model.cursorState = -1;
				if (buildPreview16.condition == EBuildCondition.OutOfVerticalConstructionHeight && !flag)
				{
					AddErrorMessage(EBuildCondition.OutOfVerticalConstructionHeight, buildPreview16);
				}
			}
		}
		if (flag32)
		{
			base.actionBuild.model.cursorState = 0;
		}
		if (!flag32 && !VFInput.onGUI)
		{
			UICursor.SetCursor(ECursor.Ban);
		}
		return flag32;
	}

	public void CreatePrebuilds()
	{
		if (bpIdWitchWillRebuildCoverBelt == null)
		{
			bpIdWitchWillRebuildCoverBelt = new int[1024];
		}
		bpIdWitchWillRebuildCoverBeltCursor = 0;
		for (int i = 0; i < bpCursor; i++)
		{
			BuildPreview buildPreview = bpPool[i];
			if (buildPreview.bpgpuiModelId <= 0 || (buildPreview.condition != EBuildCondition.Ok && buildPreview.condition != EBuildCondition.NotEnoughItem))
			{
				continue;
			}
			if (buildPreview.desc.multiLevel && buildPreview.inputFromSlot == 15)
			{
				BuildPreview input = buildPreview.input;
				bool flag = true;
				int num = 256;
				while (input != null)
				{
					if (input.condition != EBuildCondition.Ok && input.condition != EBuildCondition.NotEnoughItem)
					{
						flag = false;
						break;
					}
					input = input.input;
					if (num-- == 0)
					{
						Assert.CannotBeReached();
						break;
					}
				}
				if (!flag)
				{
					continue;
				}
			}
			if (buildPreview.desc.addonType != EAddonType.None && buildPreview.desc.addonType == EAddonType.Storage)
			{
				BuildPreview input2 = buildPreview.input;
				if (input2 != null && input2.desc.isBattleBase)
				{
					buildPreview.condition = EBuildCondition.NeedAddonStorage;
					continue;
				}
				if (input2 != null && input2.desc.isStorage && input2.condition != EBuildCondition.Ok && input2.condition != EBuildCondition.NotEnoughItem)
				{
					buildPreview.condition = input2.condition;
					continue;
				}
			}
			if (buildPreview.coverObjId > 0 && buildPreview.desc.isBelt && buildPreview.output != null && buildPreview.output.desc.isBelt && buildPreview.output.coverObjId > 0 && buildPreview.output.condition == EBuildCondition.Ok)
			{
				bpIdWitchWillRebuildCoverBelt[bpIdWitchWillRebuildCoverBeltCursor++] = i;
			}
			if (buildPreview.coverObjId == 0)
			{
				if (buildPreview.isConnNode)
				{
					buildPreview.lrot = Maths.SphericalRotation(buildPreview.lpos, 0f);
				}
				PrebuildData prebuild = default(PrebuildData);
				prebuild.isDestroyed = false;
				prebuild.protoId = (short)buildPreview.item.ID;
				prebuild.modelIndex = (short)buildPreview.desc.modelIndex;
				prebuild.pos = buildPreview.lpos;
				prebuild.pos2 = buildPreview.lpos2;
				prebuild.rot = buildPreview.lrot;
				prebuild.rot2 = buildPreview.lrot2;
				prebuild.tilt = buildPreview.tilt;
				prebuild.pickOffset = (short)buildPreview.inputOffset;
				prebuild.insertOffset = (short)buildPreview.outputOffset;
				prebuild.recipeId = buildPreview.recipeId;
				prebuild.filterId = buildPreview.filterId;
				prebuild.InitParametersArray(buildPreview.paramCount);
				for (int j = 0; j < buildPreview.paramCount; j++)
				{
					prebuild.parameters[j] = buildPreview.parameters[j];
				}
				prebuild.content = buildPreview.content;
				int itemId = buildPreview.item.ID;
				int count;
				if (base.player.inhandItemId == itemId && base.player.inhandItemCount > 0)
				{
					count = 1;
					base.player.UseHandItems(count, out var _);
				}
				else
				{
					count = 1;
					base.player.package.TakeTailItems(ref itemId, ref count, out var _);
				}
				if (count == 1)
				{
					buildPreview.objId = -factory.AddPrebuildDataWithComponents(prebuild);
					continue;
				}
				prebuild.itemRequired = 1;
				buildPreview.objId = -factory.AddPrebuildDataWithComponents(prebuild);
			}
		}
		for (int k = 0; k < bpCursor; k++)
		{
			BuildPreview buildPreview2 = bpPool[k];
			if (!buildPreview2.desc.geothermal || buildPreview2.paramCount == 0)
			{
				continue;
			}
			int num2 = buildPreview2.parameters[0];
			if (num2 == 0)
			{
				continue;
			}
			ObjectPool<DFGBaseComponent> bases = factory.enemySystem.bases;
			DFGBaseComponent[] buffer = bases.buffer;
			int cursor = bases.cursor;
			for (int l = 1; l < cursor; l++)
			{
				DFGBaseComponent dFGBaseComponent = buffer[l];
				if (dFGBaseComponent != null && dFGBaseComponent.id == l && factory.enemySystem.CheckBaseCanRemoved(dFGBaseComponent.id) == 0 && dFGBaseComponent.ruinId == num2)
				{
					factory.enemySystem.RemoveBase(dFGBaseComponent.id);
					GameMain.gameScenario.NotifyOnRemovePit();
					break;
				}
			}
		}
		bool flag2 = false;
		int num3 = 0;
		for (int m = 0; m < bpCursor; m++)
		{
			BuildPreview buildPreview3 = bpPool[m];
			if (buildPreview3.coverObjId == 0 || buildPreview3.willReconstructCover)
			{
				continue;
			}
			if (buildPreview3.willRemoveCover)
			{
				int error = 0;
				if (base.actionBuild.DoUpgradeObject(buildPreview3.coverObjId, buildPreview3.item.Grade, 0, out error))
				{
					num3++;
				}
				if (error == 1)
				{
					flag2 = true;
				}
				factory.planet.physics.SetPlanetPhysicsColliderDirty();
			}
			BuildingParameters buildingParameters = default(BuildingParameters);
			buildingParameters.CopyFromBuildPreview(buildPreview3);
			if (buildingParameters.PasteToFactoryObject(buildPreview3.coverObjId, factory))
			{
				num3++;
				if (buildPreview3.coverObjId > 0)
				{
					factory.EntityAutoReplenishIfNeeded(buildPreview3.coverObjId, Vector2.zero);
				}
			}
			buildPreview3.objId = buildPreview3.coverObjId;
		}
		for (int n = 0; n < bpCursor; n++)
		{
			BuildPreview buildPreview4 = bpPool[n];
			if (buildPreview4.coverObjId == 0 || buildPreview4.coverObjId == 0 || !buildPreview4.willReconstructCover)
			{
				continue;
			}
			if (buildPreview4.willRemoveCover)
			{
				int error2 = 0;
				if (base.actionBuild.DoUpgradeObject(buildPreview4.coverObjId, buildPreview4.item.Grade, 0, out error2))
				{
					num3++;
				}
				if (error2 == 1)
				{
					flag2 = true;
				}
				factory.planet.physics.SetPlanetPhysicsColliderDirty();
			}
			if (buildPreview4.coverObjId < 0)
			{
				factory.ReconstructTargetFinally(-buildPreview4.coverObjId);
			}
			buildPreview4.objId = buildPreview4.coverObjId;
		}
		if (num3 > 0)
		{
			VFAudio.Create("ui-click-2", null, Vector3.zero, play: true, 7, -1, -1L);
		}
		if (flag2)
		{
			VFAudio.Create("ui-error", null, Vector3.zero, play: true, 5, -1, -1L);
			UIRealtimeTip.Popup("升级物品不足".Translate(), sound: false);
		}
		for (int num4 = 0; num4 < bpCursor; num4++)
		{
			BuildPreview buildPreview5 = bpPool[num4];
			if ((buildPreview5.condition == EBuildCondition.Ok || buildPreview5.condition == EBuildCondition.NotEnoughItem || buildPreview5.condition == EBuildCondition.ConnWithErrorBuilding) && buildPreview5.objId != 0)
			{
				if (buildPreview5.outputObjId != 0)
				{
					factory.WriteObjectConn(buildPreview5.objId, buildPreview5.outputFromSlot, isOutput: true, buildPreview5.outputObjId, buildPreview5.outputToSlot);
				}
				else if (buildPreview5.output != null && (buildPreview5.output.condition == EBuildCondition.Ok || buildPreview5.output.condition == EBuildCondition.NotEnoughItem) && buildPreview5.output.objId != 0)
				{
					factory.WriteObjectConn(buildPreview5.objId, buildPreview5.outputFromSlot, isOutput: true, buildPreview5.output.objId, buildPreview5.outputToSlot);
				}
				if (buildPreview5.inputObjId != 0)
				{
					factory.WriteObjectConn(buildPreview5.objId, buildPreview5.inputToSlot, isOutput: false, buildPreview5.inputObjId, buildPreview5.inputFromSlot);
				}
				else if (buildPreview5.input != null && (buildPreview5.input.condition == EBuildCondition.Ok || buildPreview5.input.condition == EBuildCondition.NotEnoughItem) && buildPreview5.input.objId != 0)
				{
					factory.WriteObjectConn(buildPreview5.objId, buildPreview5.inputToSlot, isOutput: false, buildPreview5.input.objId, buildPreview5.inputFromSlot);
				}
			}
		}
		for (int num5 = 0; num5 < bpIdWitchWillRebuildCoverBeltCursor; num5++)
		{
			BuildPreview buildPreview6 = bpPool[bpIdWitchWillRebuildCoverBelt[num5]];
			PrebuildData prebuild2 = default(PrebuildData);
			prebuild2.isDestroyed = false;
			prebuild2.protoId = (short)buildPreview6.item.ID;
			prebuild2.modelIndex = (short)buildPreview6.desc.modelIndex;
			prebuild2.pos = buildPreview6.lpos;
			prebuild2.pos2 = buildPreview6.lpos2;
			prebuild2.rot = buildPreview6.lrot;
			prebuild2.rot2 = buildPreview6.lrot2;
			prebuild2.tilt = buildPreview6.tilt;
			prebuild2.pickOffset = (short)buildPreview6.inputOffset;
			prebuild2.insertOffset = (short)buildPreview6.outputOffset;
			prebuild2.recipeId = buildPreview6.recipeId;
			prebuild2.filterId = buildPreview6.filterId;
			prebuild2.InitParametersArray(buildPreview6.paramCount);
			for (int num6 = 0; num6 < buildPreview6.paramCount; num6++)
			{
				prebuild2.parameters[num6] = buildPreview6.parameters[num6];
			}
			int itemId2 = buildPreview6.item.ID;
			if (base.player.inhandItemId == itemId2 && base.player.inhandItemCount > 0)
			{
				int useCnt = 1;
				base.player.UseHandItems(useCnt, out var _);
			}
			else
			{
				int useCnt = 1;
				base.player.package.TakeTailItems(ref itemId2, ref useCnt, out var _);
			}
			buildPreview6.objId = -factory.AddPrebuildDataWithComponents(prebuild2);
			for (int num7 = 0; num7 < 16; num7++)
			{
				factory.ReadObjectConn(buildPreview6.coverObjId, num7, out var isOutput, out var otherObjId, out var otherSlot);
				factory.WriteObjectConn(buildPreview6.objId, num7, isOutput, otherObjId, otherSlot);
			}
			base.actionBuild.DoDismantleObject(buildPreview6.coverObjId);
			factory.BuildFinally(base.player, -buildPreview6.objId, autoRefresh: false, flattenTerrain: false);
		}
		for (int num8 = 0; num8 < bpCursor; num8++)
		{
			BuildPreview buildPreview7 = bpPool[num8];
			if ((buildPreview7.condition == EBuildCondition.Ok || buildPreview7.condition == EBuildCondition.NotEnoughItem) && buildPreview7.objId < 0)
			{
				factory.PostRefreshPrebuildDisplay(-buildPreview7.objId);
			}
		}
		if (PlayerController.buildTargetAutoMove)
		{
			base.actionBuild.buildTargetPositionWanted = castGroundPosSnapped;
		}
		if (GameMain.gameScenario != null)
		{
			GameMain.gameScenario.NotifyBlueprintUsed(blueprint);
		}
		GC.Collect();
	}

	public override void NotifyBuilt(int preObjId, int postObjId)
	{
		base.NotifyBuilt(preObjId, postObjId);
	}

	public override void NotifyDismantled(int objId)
	{
		base.NotifyDismantled(objId);
	}

	public override void NotifyKilled(int preObjId, int postObjId)
	{
		base.NotifyKilled(preObjId, postObjId);
	}

	public override void EscLogic()
	{
		bool flag = !VFInput.onGUI && VFInput.inScreen && !VFInput.inputing;
		bool flag2 = VFInput.escKey.onDown || VFInput.escape;
		bool flag3 = !VFInput._godModeMechaMove && VFInput.rtsCancel.onDown && flag;
		bool flag4 = false;
		bool flag5 = false;
		if (base.controller.cmd.stage == 0)
		{
			if (flag2 || flag3)
			{
				if (isDragging)
				{
					flag5 = true;
				}
				else
				{
					flag4 = true;
				}
				VFInput.UseEscape();
				VFInput.UseMouseRight();
			}
		}
		else if (base.controller.cmd.stage == 1 && (flag2 || flag3))
		{
			flag5 = true;
			VFInput.UseEscape();
			VFInput.UseMouseRight();
		}
		if (flag5)
		{
			ResetStates();
		}
		if (flag4)
		{
			base.player.SetHandItems(0, 0);
			_Close();
			if (VFInput._godModeMechaMove)
			{
				base.actionBuild.CloseWithoutResetAxes();
			}
			else
			{
				base.actionBuild.Close();
			}
		}
	}

	private bool AddonPass(BuildPreview bp, BuildPreviewModel bpm)
	{
		bool num = bp.desc.addonType == EAddonType.Belt;
		BuildPreview buildPreview = (num ? bp : bpm.buildPreview);
		BuildPreview buildPreview2 = (num ? bpm.buildPreview : bp);
		Pose[] addonAreaColPoses = buildPreview.desc.addonAreaColPoses;
		Vector3[] addonAreaSize = buildPreview.desc.addonAreaSize;
		bool flag = false;
		Vector3 rhs = Vector3.forward;
		if (buildPreview2.input == null && buildPreview2.output != null)
		{
			flag = true;
			rhs = (buildPreview2.output.lpos - buildPreview2.lpos).normalized;
		}
		if (buildPreview2.input != null && buildPreview2.output == null)
		{
			flag = true;
			rhs = (buildPreview2.lpos - buildPreview2.input.lpos).normalized;
		}
		bool flag2 = false;
		for (int i = 0; i < addonAreaColPoses.Length; i++)
		{
			bool flag3 = false;
			if ((buildPreview.lpos + buildPreview.lrot * buildPreview.desc.addonAreaPoses[i].position - buildPreview2.lpos).sqrMagnitude < 0.05f)
			{
				buildPreview.addonbp = buildPreview2;
				flag3 = true;
			}
			Vector3 vector = buildPreview.lpos + buildPreview.lrot * (addonAreaColPoses[i].position + addonAreaColPoses[i].forward * addonAreaSize[i].z * 3f);
			Vector3 vector2 = buildPreview.lpos + buildPreview.lrot * (addonAreaColPoses[i].position - addonAreaColPoses[i].forward * addonAreaSize[i].z * 3f);
			float num2 = Maths.DistancePointLine(buildPreview2.lpos, vector, vector2);
			float num3 = 1f;
			if (flag)
			{
				num3 = Mathf.Abs(Vector3.Dot((vector2 - vector).normalized, rhs));
			}
			flag3 = flag3 || num2 < 0.3f;
			flag3 = flag3 && num3 > 0.95f;
			flag2 = flag2 || flag3;
		}
		return flag2;
	}

	public void SyncAnimBuffer()
	{
		if (animBuffer != null)
		{
			animBuffer.SetData(animPool);
		}
	}

	public void SyncSignBuffer()
	{
		if (bpSignBuffer != null)
		{
			bpSignBuffer.SetData(signPool);
		}
	}

	public void SyncReformBuffer()
	{
		if (previewReform != null)
		{
			if (previewReformBuffer == null || previewReformBuffer.count != (previewReform.Length + 3) / 4)
			{
				if (previewReformBuffer != null)
				{
					previewReformBuffer.Dispose();
				}
				previewReformBuffer = new ComputeBuffer((previewReform.Length + 3) / 4, 4, ComputeBufferType.Default);
			}
			previewReformBuffer.SetData(previewReform);
		}
		if (previewReformColors != null && (previewReformColorBuffer == null || previewReformColorBuffer.count != previewReformColors.Length))
		{
			if (previewReformColorBuffer != null)
			{
				previewReformColorBuffer.Dispose();
			}
			previewReformColorBuffer = new ComputeBuffer(previewReformColors.Length, 4, ComputeBufferType.Default);
		}
	}

	public void AddBPGPUIModel(BuildPreview _bp)
	{
		if (_bp == null || _bp.bpgpuiModelId <= 0 || !_bp.needModel)
		{
			return;
		}
		ModelProto modelProto = LDB.models.Select(_bp.desc.modelIndex);
		Color32 previewColor = GetPreviewColor(_bp);
		if (modelProto.RendererType == 2)
		{
			bool flag = _bp.input != null && !_bp.input.desc.isBelt;
			bool flag2 = _bp.output != null && !_bp.output.desc.isBelt;
			if (_bp.outputObjId != 0 && !ObjectIsBelt(_bp.outputObjId))
			{
				flag2 = true;
			}
			if (_bp.inputObjId != 0 && !ObjectIsBelt(_bp.inputObjId))
			{
				flag = true;
			}
			animPool[_bp.bpgpuiModelId].state = (uint)((previewColor.r << 24) + (previewColor.g << 16) + (previewColor.b << 8) + previewColor.a);
			planet.factoryModel.bpgpuiManager.AddBuildPreviewModel(_bp.desc.modelIndex, out _bp.bpgpuiModelInstIndex, _bp.bpgpuiModelId, _bp.lpos, _bp.lrot, _bp.lpos2, _bp.lrot2, flag ? 1 : 0, flag2 ? 1 : 0, setBuffer: false);
		}
		else if (modelProto.RendererType == 3)
		{
			animPool[_bp.bpgpuiModelId].state = (uint)((previewColor.r << 24) + (previewColor.g << 16) + (previewColor.b << 8) + previewColor.a);
			planet.factoryModel.bpgpuiManager.AddBuildPreviewModel(_bp.desc.modelIndex, out _bp.bpgpuiModelInstIndex, _bp.bpgpuiModelId, _bp.lpos, _bp.lrot, 0u, setBuffer: false);
		}
		else
		{
			animPool[_bp.bpgpuiModelId].state = (uint)((previewColor.r << 24) + (previewColor.g << 16) + (previewColor.b << 8) + previewColor.a);
			planet.factoryModel.bpgpuiManager.AddBuildPreviewModel(_bp.desc.modelIndex, out _bp.bpgpuiModelInstIndex, _bp.bpgpuiModelId, _bp.lpos, _bp.lrot, setBuffer: false);
		}
	}

	public void AlterBPGPUIModel(BuildPreview _bp)
	{
		if (_bp == null || _bp.bpgpuiModelId <= 0 || !_bp.needModel)
		{
			return;
		}
		ModelProto modelProto = LDB.models.Select(_bp.desc.modelIndex);
		Color32 previewColor = GetPreviewColor(_bp);
		if (modelProto.RendererType == 2)
		{
			bool flag = _bp.input != null && !_bp.input.desc.isBelt;
			bool flag2 = _bp.output != null && !_bp.output.desc.isBelt;
			if (_bp.outputObjId != 0 && !ObjectIsBelt(_bp.outputObjId))
			{
				flag2 = true;
			}
			if (_bp.inputObjId != 0 && !ObjectIsBelt(_bp.inputObjId))
			{
				flag = true;
			}
			animPool[_bp.bpgpuiModelId].state = (uint)((previewColor.r << 24) + (previewColor.g << 16) + (previewColor.b << 8) + previewColor.a);
			planet.factoryModel.bpgpuiManager.AlterBuildPreviewModel(_bp.desc.modelIndex, _bp.bpgpuiModelInstIndex, _bp.bpgpuiModelId, _bp.lpos, _bp.lrot, _bp.lpos2, _bp.lrot2, flag ? 1 : 0, flag2 ? 1 : 0, setBuffer: false);
		}
		else if (modelProto.RendererType == 3)
		{
			animPool[_bp.bpgpuiModelId].state = (uint)((previewColor.r << 24) + (previewColor.g << 16) + (previewColor.b << 8) + previewColor.a);
			planet.factoryModel.bpgpuiManager.AlterBuildPreviewModel(_bp.desc.modelIndex, _bp.bpgpuiModelInstIndex, _bp.bpgpuiModelId, _bp.lpos, _bp.lrot, 0u, setBuffer: false);
		}
		else
		{
			animPool[_bp.bpgpuiModelId].state = (uint)((previewColor.r << 24) + (previewColor.g << 16) + (previewColor.b << 8) + previewColor.a);
			planet.factoryModel.bpgpuiManager.AlterBuildPreviewModel(_bp.desc.modelIndex, _bp.bpgpuiModelInstIndex, _bp.bpgpuiModelId, _bp.lpos, _bp.lrot, setBuffer: false);
		}
	}

	private Color32 GetPreviewColor(BuildPreview _bp)
	{
		Color32 color = Color.clear;
		if (base.controller.cmd.stage == 0)
		{
			if ((_bp.condition == EBuildCondition.BlueprintAreaNotEnoughSpace && BlueprintUtils.IsPolePoint(_bp.lpos)) || _bp.condition == EBuildCondition.BlueprintBPOverlap)
			{
				color = Color.clear;
			}
			else if (_bp.condition != EBuildCondition.Ok || !bMeetTech)
			{
				color = Configs.builtin.pasteErrorColor;
				if (highlightItems.ContainsKey(_bp.item.ID))
				{
					switch (highlightItems[_bp.item.ID])
					{
					case 1u:
						color = Color.Lerp(color, Configs.builtin.blueprintHighlightColor1, 0.1f);
						break;
					case 2u:
						color = Color.Lerp(color, Configs.builtin.blueprintHighlightColor2, 0.1f);
						break;
					case 3u:
						color = Color.Lerp(color, Configs.builtin.blueprintHighlightColor3, 0.1f);
						break;
					}
				}
			}
			else
			{
				color = Configs.builtin.pasteConfirmOkColor;
				if (highlightItems.ContainsKey(_bp.item.ID))
				{
					switch (highlightItems[_bp.item.ID])
					{
					case 1u:
						color = Configs.builtin.blueprintHighlightColor1;
						break;
					case 2u:
						color = Configs.builtin.blueprintHighlightColor2;
						break;
					case 3u:
						color = Configs.builtin.blueprintHighlightColor3;
						break;
					}
				}
			}
		}
		else if (base.controller.cmd.stage == 1)
		{
			if (_bp.condition == EBuildCondition.BlueprintBPOverlap || (onlyShowErrorModel && _bp.condition == EBuildCondition.Ok) || (hideErrorModel && _bp.condition != EBuildCondition.Ok))
			{
				color = Color.clear;
			}
			else if (_bp.condition == EBuildCondition.NeedConn)
			{
				color = Configs.builtin.pasteConfirmNeedConnColor;
			}
			else if (_bp.condition != EBuildCondition.Ok && _bp.condition != EBuildCondition.NotEnoughItem)
			{
				color = Configs.builtin.pasteErrorColor;
				if (highlightItems.ContainsKey(_bp.item.ID))
				{
					switch (highlightItems[_bp.item.ID])
					{
					case 1u:
						color = Color.Lerp(color, Configs.builtin.pasteErrorHighlightColor, 0.3f);
						break;
					case 2u:
						color = Color.Lerp(color, Configs.builtin.pasteErrorHighlightColor, 0.6f);
						break;
					case 3u:
						color = Color.Lerp(color, Configs.builtin.pasteErrorHighlightColor, 0.9f);
						break;
					}
				}
			}
			else
			{
				color = Configs.builtin.pasteConfirmOkColor;
				if (highlightItems.ContainsKey(_bp.item.ID))
				{
					switch (highlightItems[_bp.item.ID])
					{
					case 1u:
						color = Configs.builtin.blueprintHighlightColor1;
						break;
					case 2u:
						color = Configs.builtin.blueprintHighlightColor2;
						break;
					case 3u:
						color = Configs.builtin.blueprintHighlightColor3;
						break;
					}
				}
			}
		}
		return color;
	}

	public void ResetBuildPreviews()
	{
		if (planet != null && planet.factoryLoaded && planet.factoryModel.bpgpuiManager != null)
		{
			planet.factoryModel.bpgpuiManager.Reset();
		}
		if (bpPool != null)
		{
			for (int i = 0; i < bpPool.Length; i++)
			{
				if (bpPool[i] != null)
				{
					bpPool[i].Free();
				}
			}
		}
		bpCursor = 0;
		if (animPool != null)
		{
			Array.Clear(animPool, 0, animPool.Length);
			animBuffer.SetData(animPool);
		}
		if (signPool != null)
		{
			Array.Clear(signPool, 0, signPool.Length);
			bpSignBuffer.SetData(signPool);
		}
		if (previewReform != null)
		{
			Array.Clear(previewReform, 0, previewReform.Length);
			previewReformBuffer.SetData(previewReform);
		}
	}

	public void RefreshPreviewReformColor()
	{
		uint[] array = blueprint?.reformData?.customReformColors;
		int num = ((usePalette && array != null) ? array.Length : 16);
		int num2 = 16 + num;
		if (previewReformColors == null || previewReformColors.Length < num2)
		{
			previewReformColors = new uint[num2];
		}
		for (int i = 0; i < 16; i++)
		{
			Color32 color = Configs.builtin.reformColors[i];
			previewReformColors[i] = (uint)((color.r << 24) | (color.g << 16) | (color.b << 8) | color.a);
		}
		if (usePalette)
		{
			if (array != null && array.Length != 0)
			{
				Array.Copy(array, 0, previewReformColors, 16, num);
			}
		}
		else
		{
			Color[] array2 = factory?.platformSystem?.reformCustomColors;
			if (array2 != null)
			{
				for (int j = 0; j < 16; j++)
				{
					Color32 color2 = array2[j];
					previewReformColors[16 + j] = (uint)((color2.r << 24) | (color2.g << 16) | (color2.b << 8) | color2.a);
				}
			}
		}
		if (previewReformColorBuffer == null || previewReformColorBuffer.count != previewReformColors.Length)
		{
			if (previewReformColorBuffer != null)
			{
				previewReformColorBuffer.Dispose();
			}
			previewReformColorBuffer = new ComputeBuffer(previewReformColors.Length, 4, ComputeBufferType.Default);
		}
		previewReformColorBuffer.SetData(previewReformColors);
	}

	public void FreeBuildPreviews()
	{
		if (planet != null && planet.factoryLoaded && planet.factoryModel.bpgpuiManager != null)
		{
			planet.factoryModel.bpgpuiManager.Reset();
		}
		if (bpPool != null)
		{
			for (int i = 0; i < bpPool.Length; i++)
			{
				if (bpPool[i] != null)
				{
					bpPool[i].Free();
					bpPool[i] = null;
				}
			}
			bpPool = null;
		}
		bpCursor = 0;
		if (animPool != null)
		{
			Array.Clear(animPool, 0, animPool.Length);
			animPool = null;
		}
		if (animBuffer != null)
		{
			animBuffer.Release();
			animBuffer = null;
		}
		if (signPool != null)
		{
			Array.Clear(signPool, 0, signPool.Length);
			signPool = null;
		}
		if (previewReform != null)
		{
			Array.Clear(previewReform, 0, previewReform.Length);
			previewReform = null;
		}
		if (previewReformBuffer != null)
		{
			previewReformBuffer.Release();
			previewReformBuffer = null;
		}
		if (previewReformColors != null)
		{
			Array.Clear(previewReformColors, 0, previewReformColors.Length);
			previewReformColors = null;
		}
		if (previewReformColorBuffer != null)
		{
			previewReformColorBuffer.Release();
			previewReformColorBuffer = null;
		}
		if (bpSignBuffer != null)
		{
			bpSignBuffer.Release();
			bpSignBuffer = null;
		}
		if (bpSignMat != null)
		{
			UnityEngine.Object.Destroy(bpSignMat);
			bpSignMat = null;
		}
	}

	public void AddErrorMessage(EBuildCondition _bdCondition, BuildPreview _bp = null)
	{
		if (_bdCondition == EBuildCondition.Ok || _bdCondition == EBuildCondition.NotEnoughItem || _bdCondition == EBuildCondition.BlueprintBPOverlap)
		{
			return;
		}
		if (_bp == null)
		{
			if (_tmp_error_types == null)
			{
				_tmp_error_types = new List<EBuildCondition>();
			}
			if (!_tmp_error_types.Contains(_bdCondition) && (_bdCondition == EBuildCondition.BlueprintReformNeedTech || !_tmp_error_types.Contains(EBuildCondition.BlueprintNeedTech)) && (_bdCondition == EBuildCondition.BlueprintNeedTech || !_tmp_error_types.Contains(EBuildCondition.BlueprintReformNeedTech)) && _tmp_error_types.Count < 8)
			{
				_tmp_error_types.Add(_bdCondition);
			}
			return;
		}
		if (_tmpErrorBuildings == null)
		{
			_tmpErrorBuildings = new ulong[1024];
		}
		if (errorGrid == null)
		{
			errorGrid = new Dictionary<uint, uint>();
		}
		if (_tmpErrorTipsCursor >= _tmpErrorBuildings.Length)
		{
			ExpandArrayCapacity(ref _tmpErrorBuildings);
		}
		ushort num = (ushort)(_bp.lpos.x * 16f + 32768f);
		ushort num2 = (ushort)(_bp.lpos.y * 16f + 32768f);
		ushort num3 = (ushort)(_bp.lpos.z * 16f + 32768f);
		uint num4 = (uint)((num >>> 7 << 18) | (num2 >>> 7 << 9) | (num3 >>> 7));
		if (!errorGrid.ContainsKey(num4))
		{
			errorGrid[num4] = num4;
		}
		_tmpErrorBuildings[_tmpErrorTipsCursor++] = (ulong)((long)_bdCondition << 48) | ((ulong)num << 32) | ((ulong)num2 << 16) | num3;
	}

	public void TranslateErrorType(bool force = false)
	{
		if (cursorValid || force)
		{
			if (_tmp_error_types == null)
			{
				_tmp_error_types = new List<EBuildCondition>();
			}
			if (_tmp_error_types.Count > 0 || _tmpErrorTipsCursor > 0)
			{
				stageMessage = "蓝图只显示正常建筑提示".Translate() + "\r\n" + "蓝图只显示异常建筑提示".Translate();
			}
			else
			{
				stageMessage = "";
			}
		}
	}

	public void ClearErrorMessage(bool force = false)
	{
		if (!force && base.controller.cmd.stage != 0)
		{
			return;
		}
		if (_tmp_error_types != null)
		{
			_tmp_error_types.Clear();
		}
		_tmpErrorTipsCursor = 0;
		if (rootGridErrors != null)
		{
			foreach (HashSet<EBuildCondition> value in rootGridErrors.Values)
			{
				value.Clear();
			}
			rootGridErrors.Clear();
		}
		if (rootGridCenter != null)
		{
			rootGridCenter.Clear();
		}
		if (errorGrid != null)
		{
			errorGrid.Clear();
		}
		stageMessage = "";
		if (base.actionBuild != null && base.actionBuild.model != null)
		{
			base.actionBuild.model.cursorState = 0;
		}
		estReformCount = 0;
		estNeedSandCount = 0;
	}

	private void OnCameraPostRender(Camera cam)
	{
		if (!GameMain.isPaused && !GameMain.inOtherScene && planet != null && planet.factoryLoaded && bpCursor > 0 && planet == GameMain.localPlanet && !base.actionBuild.model.factoryModel.disableEntitySigns && EntitySignRenderer.entitySignOn)
		{
			DeepProfiler.BeginSample(DPEntry.Gizmos, -1, -1L);
			if (bpSignMat == null)
			{
				bpSignMat = UnityEngine.Object.Instantiate(Configs.builtin.entitySignMat);
			}
			Shader.SetGlobalFloat("_Global_ShowEntitySign", (EntitySignRenderer.showSign && EntitySignRenderer.entitySignOn) ? 1f : 0f);
			Shader.SetGlobalFloat("_Global_ShowEntityIcon", (EntitySignRenderer.showIcon && EntitySignRenderer.entitySignOn) ? 1f : 0f);
			bpSignMat.SetBuffer("_SignBuffer", bpSignBuffer);
			bpSignMat.SetPass(0);
			Graphics.DrawProceduralNow(MeshTopology.Quads, 8 * (bpCursor + 1));
			DeepProfiler.EndSample(-1, -2L);
		}
	}

	public void ErrorGridClustering()
	{
		if (errorGrid == null || errorGrid.Count == 0)
		{
			return;
		}
		foreach (uint item2 in new List<uint>(errorGrid.Keys))
		{
			if (errorGrid.ContainsKey(item2 - 262657))
			{
				MergeGrid(item2 - 262657, item2);
			}
			if (errorGrid.ContainsKey(item2 - 262656))
			{
				MergeGrid(item2 - 262656, item2);
			}
			if (errorGrid.ContainsKey(item2 - 262655))
			{
				MergeGrid(item2 - 262655, item2);
			}
			if (errorGrid.ContainsKey(item2 - 262145))
			{
				MergeGrid(item2 - 262145, item2);
			}
			if (errorGrid.ContainsKey(item2 - 262144))
			{
				MergeGrid(item2 - 262144, item2);
			}
			if (errorGrid.ContainsKey(item2 - 262143))
			{
				MergeGrid(item2 - 262143, item2);
			}
			if (errorGrid.ContainsKey(item2 - 261633))
			{
				MergeGrid(item2 - 261633, item2);
			}
			if (errorGrid.ContainsKey(item2 - 261632))
			{
				MergeGrid(item2 - 261632, item2);
			}
			if (errorGrid.ContainsKey(item2 - 982527))
			{
				MergeGrid(item2 - 982527, item2);
			}
			if (errorGrid.ContainsKey(item2 - 512))
			{
				MergeGrid(item2 - 512, item2);
			}
			if (errorGrid.ContainsKey(item2 - 513))
			{
				MergeGrid(item2 - 513, item2);
			}
			if (errorGrid.ContainsKey(item2 - 1))
			{
				MergeGrid(item2 - 1, item2);
			}
			if (errorGrid.ContainsKey(item2 - 511))
			{
				MergeGrid(item2 - 511, item2);
			}
		}
		if (rootGridCenter == null)
		{
			rootGridCenter = new Dictionary<uint, Vector4>();
		}
		foreach (uint item3 in new List<uint>(errorGrid.Keys))
		{
			uint num = FindRootIndex(item3);
			errorGrid[item3] = num;
			if (rootGridCenter.ContainsKey(num))
			{
				rootGridCenter[num] += new Vector4((item3 >> 18) & 0x1FF, (item3 >> 9) & 0x1FF, item3 & 0x1FF, 1f);
			}
			else
			{
				rootGridCenter[num] = new Vector4((item3 >> 18) & 0x1FF, (item3 >> 9) & 0x1FF, item3 & 0x1FF, 1f);
			}
		}
		foreach (uint item4 in new List<uint>(rootGridCenter.Keys))
		{
			Vector4 vector = rootGridCenter[item4];
			int num2 = (int)(vector.w + 0.1f);
			rootGridCenter[item4] = new Vector4(vector.x / (float)num2, vector.y / (float)num2, vector.z / (float)num2, float.MaxValue);
		}
		if (rootGridErrors == null)
		{
			rootGridErrors = new Dictionary<uint, HashSet<EBuildCondition>>();
		}
		int tmpErrorTipsCursor = _tmpErrorTipsCursor;
		_tmpErrorTipsCursor = 0;
		for (int i = 0; i < tmpErrorTipsCursor; i++)
		{
			ulong num3 = _tmpErrorBuildings[i];
			uint num4 = (uint)((num3 & 0xFFFF00000000L) >> 39);
			uint num5 = (uint)((num3 & 0xFFFF0000u) >> 23);
			uint num6 = (uint)((num3 & 0xFFFF) >> 7);
			uint num7 = (num4 << 18) | (num5 << 9) | num6;
			uint key = (((errorGrid[num7] & 0xF8000000u) == 0) ? errorGrid[num7] : num7);
			EBuildCondition item = (EBuildCondition)(num3 >> 48);
			if (rootGridErrors.ContainsKey(key))
			{
				rootGridErrors[key].Add(item);
			}
			else
			{
				rootGridErrors[key] = new HashSet<EBuildCondition> { item };
				errorGrid[key] = (uint)(-134217728 | _tmpErrorTipsCursor++);
			}
			Vector4 vector2 = rootGridCenter[key];
			float num8 = ((float)num4 - vector2.x) * ((float)num4 - vector2.x) + ((float)num5 - vector2.y) * ((float)num5 - vector2.y) + ((float)num6 - vector2.z) * ((float)num6 - vector2.z);
			if (num8 < vector2.w)
			{
				rootGridCenter[key] = new Vector4(vector2.x, vector2.y, vector2.z, num8);
				_tmpErrorBuildings[errorGrid[key] & 0x7FFFFFF] = _tmpErrorBuildings[i];
			}
		}
		foreach (uint key2 in rootGridCenter.Keys)
		{
			errorGrid[key2] = key2;
		}
		uint FindRootIndex(uint index)
		{
			uint num9 = errorGrid[index] & 0x7FFFFFF;
			if (num9 != index)
			{
				uint num10 = FindRootIndex(num9);
				errorGrid[index] = (errorGrid[index] & 0xF8000000u) | num10;
			}
			return errorGrid[index] & 0x7FFFFFF;
		}
		void MergeGrid(uint index, uint index2)
		{
			uint num9 = FindRootIndex(index);
			uint num10 = FindRootIndex(index2);
			if (num9 != num10)
			{
				uint num11 = errorGrid[num9] & 0xF8000000u;
				uint num12 = errorGrid[num10] & 0xF8000000u;
				if (num11 > num12)
				{
					errorGrid[num10] = num12 | num9;
				}
				else if (num11 < num12)
				{
					errorGrid[num9] = num11 | num10;
				}
				else
				{
					errorGrid[num10] = num12 | num9;
					errorGrid[num9] += 134217728u;
				}
			}
		}
	}

	private bool DetermineReforms()
	{
		int costSandPoint = 0;
		int remSandPoint = 0;
		int count = 0;
		float realRadius = planet.realRadius;
		PlanetRawData data = planet.data;
		BuildTool_Reform reformTool = base.player.controller.actionBuild.reformTool;
		int type = reformTool?.brushType ?? 0;
		int color = reformTool?.brushColor ?? 0;
		PlatformSystem platformSystem = factory.platformSystem;
		float radiusCoef = 1f;
		platformSystem.EnsureReformData();
		if (tmp_entity_ids == null)
		{
			tmp_entity_ids = new int[1024];
		}
		else
		{
			Array.Clear(tmp_entity_ids, 0, tmp_entity_ids.Length);
		}
		if (tmpRemovedDFGBaseRuinIds == null)
		{
			tmpRemovedDFGBaseRuinIds = new Dictionary<int, byte>(4);
		}
		else
		{
			tmpRemovedDFGBaseRuinIds.Clear();
		}
		if (testModLevel == null)
		{
			testModLevel = new Dictionary<int, int>();
		}
		else
		{
			testModLevel.Clear();
		}
		if ((result & EBlueprintPasteResult.HasReform) > EBlueprintPasteResult.None)
		{
			int num = dotsCursor * blueprint.reformData.reformCount;
			radiusCoef = ((num < 100) ? 1f : ((num >= 1000) ? 0.3f : 0.6f));
			HashSet<int> removableDFGBaseRuinIds = factory.GetRemovableDFGBaseRuinIds();
			RuinData[] ruinPool = factory.ruinPool;
			foreach (int item in removableDFGBaseRuinIds)
			{
				Vector3 normalized = ruinPool[item].pos.normalized;
				float num2 = Mathf.Asin(Mathf.Clamp(normalized.y, -0.99999f, 0.99999f));
				float num3 = Mathf.Atan2(normalized.x, 0f - normalized.z);
				float num4 = num2 / (MathF.PI * 2f) * (float)segment * 5f;
				int num5 = latitudeCount / 2;
				int num6 = PlanetGrid.DetermineLongitudeSegmentCount((int)Mathf.Abs(num4 / 5f), segment);
				float num7 = num3 / (MathF.PI * 2f) * (float)num6 * 5f;
				int num8 = num6 * 5 / 2;
				int y = (int)((num4 >= 0f) ? num4 : ((float)num5 - num4));
				if (num7 > (float)num8)
				{
					num7 = num7 - (float)(num6 * 5) - 1f;
				}
				else if (num7 < (float)(-num8))
				{
					num7 = (float)(num6 * 5) + num7 + 1f;
				}
				int x = (int)((num7 >= 0f) ? num7 : ((float)num8 - num7));
				int reformIndex = platformSystem.GetReformIndex(x, y);
				if (previewReform[reformIndex] > 0 && previewReform[reformIndex] < 254)
				{
					costSandPoint += 300000;
					tmpRemovedDFGBaseRuinIds[item] = previewReform[reformIndex];
				}
			}
			int[] reformOffsets = platformSystem.reformOffsets;
			int num9 = 1;
			if (reformFillOnly)
			{
				costSandPoint = 0;
				foreach (KeyValuePair<int, byte> tmpRemovedDFGBaseRuinId in tmpRemovedDFGBaseRuinIds)
				{
					SetPreviewReformsCircle(ruinPool[tmpRemovedDFGBaseRuinId.Key].pos, 11.25f, segment, latitudeCount, realRadius, platformSystem, byte.MaxValue);
				}
				if (planet.waterItemId == -2)
				{
					for (int i = 0; i < previewReform.Length; i++)
					{
						if (i >= reformOffsets[num9])
						{
							num9++;
						}
						if (previewReform[i] > 0 && previewReform[i] < 254)
						{
							previewReform[i] = 254;
						}
					}
				}
				else if (saveReform)
				{
					int num10 = latitudeCount / 2;
					for (int j = 0; j < 2; j++)
					{
						int num11 = 0;
						for (int k = 0; k < 4; k++)
						{
							for (float num12 = (float)(j - num10) + 0.5f; num12 < (float)num10; num12 += 2f)
							{
								int num13 = (int)((num12 >= 0f) ? num12 : ((float)num10 - num12));
								int num14 = reformOffsets[num13];
								int num15 = (reformOffsets[num13 + 1] - num14) / 2;
								for (float num16 = (float)((num11 + num13) % 4 - num15) + 0.5f; num16 < (float)num15; num16 += 4f)
								{
									int num17 = (int)((num16 >= 0f) ? num16 : ((float)num15 - num16));
									int num18 = num14 + num17;
									if (previewReform[num18] <= 0 || previewReform[num18] >= 254)
									{
										continue;
									}
									if (platformSystem.IsTerrainReformed(platformSystem.GetReformType(num18)))
									{
										previewReform[num18] = 254;
										continue;
									}
									int costSandPoint2 = 0;
									int remSandPoint2 = 0;
									GetLatAndLngRadByReformOffset(num17, num13, out var lngRad, out var latRad);
									testModLevel.Clear();
									TryComputeFlattenTerrainReform(lngRad, latRad, ref costSandPoint2, ref remSandPoint2, testModLevel, out var hasDepression, radiusCoef);
									if (hasDepression)
									{
										count++;
										costSandPoint += costSandPoint2;
										remSandPoint += remSandPoint2;
										foreach (KeyValuePair<int, int> item2 in testModLevel)
										{
											tmpModLevel[item2.Key] = item2.Value;
										}
									}
									else
									{
										previewReform[num18] = 254;
									}
								}
							}
							num11 += 2;
							if (num11 >= 4)
							{
								num11 = 1;
							}
						}
					}
				}
				else
				{
					for (int l = 0; l < previewReform.Length; l++)
					{
						if (l >= reformOffsets[num9])
						{
							num9++;
						}
						if (previewReform[l] <= 0 || previewReform[l] >= 254)
						{
							continue;
						}
						if (platformSystem.IsTerrainReformed(platformSystem.GetReformType(l)))
						{
							previewReform[l] = 254;
							continue;
						}
						int costSandPoint3 = 0;
						int remSandPoint3 = 0;
						testModLevel.Clear();
						GetLatAndLngRadByReformOffset(l - reformOffsets[num9 - 1], num9 - 1, out var lngRad2, out var latRad2);
						TryComputeFlattenTerrainReformOnOrigin(lngRad2, latRad2, ref costSandPoint3, ref remSandPoint3, testModLevel, out var hasDepression2, radiusCoef);
						if (hasDepression2)
						{
							count++;
							costSandPoint += costSandPoint3;
							remSandPoint += remSandPoint3;
							foreach (KeyValuePair<int, int> item3 in testModLevel)
							{
								tmpModLevel[item3.Key] = item3.Value;
							}
						}
						else
						{
							previewReform[l] = 254;
						}
					}
				}
				foreach (KeyValuePair<int, byte> tmpRemovedDFGBaseRuinId2 in tmpRemovedDFGBaseRuinIds)
				{
					TryRemoveDFGBase(ruinPool[tmpRemovedDFGBaseRuinId2.Key].pos, segment, latitudeCount, realRadius, platformSystem, out var testCostSandPoint, out var testGetSandPoint, out var _, ref tmpModLevel, radiusCoef);
					SetPreviewReformsCircle(ruinPool[tmpRemovedDFGBaseRuinId2.Key].pos, 11.25f, segment, latitudeCount, realRadius, platformSystem, tmpRemovedDFGBaseRuinId2.Value);
					costSandPoint += testCostSandPoint;
					remSandPoint += testGetSandPoint;
				}
				if (tmpRemovedDFGBaseRuinIds.Count > 0)
				{
					estReformCount = 0;
					for (int m = 0; m < previewReform.Length; m++)
					{
						if (previewReform[m] > 0 && previewReform[m] < 254 && !platformSystem.IsTerrainReformed(m))
						{
							estReformCount++;
						}
					}
				}
			}
			else
			{
				for (int n = 0; n < previewReform.Length; n++)
				{
					if (n >= reformOffsets[num9])
					{
						num9++;
					}
					if (previewReform[n] > 0 && previewReform[n] < 254)
					{
						GetLatAndLngRadByReformOffset(n - reformOffsets[num9 - 1], num9 - 1, out var lngRad3, out var latRad3);
						ComputeFlattenTerrainReform(lngRad3, latRad3, ref costSandPoint, ref remSandPoint, radiusCoef);
						if (!platformSystem.IsTerrainReformed(platformSystem.GetReformType(n)))
						{
							count++;
						}
					}
				}
			}
		}
		else if ((result & EBlueprintPasteResult.BuildingNeedReform) > EBlueprintPasteResult.None)
		{
			if (reformGridIds == null || reformGridIds.Count == 0)
			{
				return true;
			}
			int num = reformGridIds.Count;
			radiusCoef = ((num < 100) ? 1f : ((num >= 1000) ? 0.3f : 0.6f));
			int num19 = 0;
			int[] array = reformGridIds.ToArray();
			foreach (int num20 in array)
			{
				int reformIndex2 = factory.platformSystem.GetReformIndex(num20 >> 16, num20 & 0xFFFF);
				if (platformSystem.IsReformBanned(reformIndex2) || platformSystem.IsTerrainReformed(platformSystem.GetReformType(reformIndex2)))
				{
					reformGridIds.Remove(num20);
					continue;
				}
				int costSandPoint4 = 0;
				int remSandPoint4 = 0;
				GetLatAndLngRadByGridId(num20, out var lngRad4, out var latRad4);
				testModLevel.Clear();
				TryComputeFlattenTerrainReform(lngRad4, latRad4, ref costSandPoint4, ref remSandPoint4, testModLevel, out var hasDepression3, radiusCoef);
				if (hasDepression3)
				{
					costSandPoint += costSandPoint4;
					remSandPoint += remSandPoint4;
					foreach (KeyValuePair<int, int> item4 in testModLevel)
					{
						tmpModLevel[item4.Key] = item4.Value;
					}
				}
				else
				{
					reformGridIds.Remove(num20);
				}
			}
			count = reformGridIds.Count - num19;
		}
		long sandCount = base.player.sandCount;
		int itemId = 1131;
		int count2 = count;
		tmpPackage.TakeTailItemsWithIncTable(itemId, ref count2, out var inc, ref tmpReformIncTable);
		Array.Copy(base.player.package.grids, tmpPackage.grids, tmpPackage.grids.Length);
		int num21 = (GameMain.sandboxToolsEnabled ? count : count2);
		string text = ((count > num21) ? ("物品不足".Translate() + "\n") : "");
		if (count == num21 || (count2 > 0 && reformPartialPaste && (result & EBlueprintPasteResult.HasReform) > EBlueprintPasteResult.None))
		{
			int num22 = 0;
			double num23 = 1.0;
			if (num21 == 0 && count > 0)
			{
				UIRealtimeTip.Popup("物品不足".Translate(), sound: true, 1);
				tmpModLevel.Clear();
				return false;
			}
			if (!GameMain.data.history.HasFeatureKey(1100001) || !GameMain.sandboxToolsEnabled)
			{
				if (count > 0)
				{
					int num24 = inc / count;
					float num25 = (inc - num24 * count) / count;
					if (num24 > 10)
					{
						num24 = 10;
					}
					int num26 = num24 + 1;
					if (num26 > 10)
					{
						num26 = 10;
					}
					num23 = 1.0 + ((double)(1f - num25) * Cargo.incTableMilli[num24] + (double)num25 * Cargo.incTableMilli[num26]);
					num22 = (int)(((double)costSandPoint / num23 - (double)remSandPoint * num23) / 3.0);
				}
				else
				{
					num22 = (costSandPoint - remSandPoint) / 3;
				}
			}
			if (sandCount < num22)
			{
				if (!reformPartialPaste || (result & EBlueprintPasteResult.HasReform) == 0)
				{
					UIRealtimeTip.Popup(text + "沙土不足".Translate());
					tmpModLevel.Clear();
					return false;
				}
				text = text + "沙土不足".Translate() + "\n";
			}
			if (!string.IsNullOrEmpty(text))
			{
				tmpModLevel.Clear();
				RuinData[] ruinPool2 = factory.ruinPool;
				int num27 = num21;
				long num28 = sandCount * 3;
				foreach (KeyValuePair<int, byte> tmpRemovedDFGBaseRuinId3 in tmpRemovedDFGBaseRuinIds)
				{
					SetPreviewReformsCircle(ruinPool2[tmpRemovedDFGBaseRuinId3.Key].pos, 11.25f, segment, latitudeCount, realRadius, platformSystem, byte.MaxValue);
				}
				int[] reformOffsets2 = platformSystem.reformOffsets;
				int num29 = 1;
				for (int num30 = 0; num30 < previewReform.Length; num30++)
				{
					if (num30 >= reformOffsets2[num29])
					{
						num29++;
					}
					if (previewReform[num30] <= 0 || previewReform[num30] >= byte.MaxValue)
					{
						continue;
					}
					if (num27 <= 0)
					{
						previewReform[num30] = byte.MaxValue;
						continue;
					}
					int costSandPoint5 = 0;
					int remSandPoint5 = 0;
					GetLatAndLngRadByReformOffset(num30 - reformOffsets2[num29 - 1], num29 - 1, out var lngRad5, out var latRad5);
					testModLevel.Clear();
					TryComputeFlattenTerrainReform(lngRad5, latRad5, ref costSandPoint5, ref remSandPoint5, testModLevel, out var _, radiusCoef);
					int num31 = (int)((double)costSandPoint5 / num23 - (double)remSandPoint5 * num23);
					if (num31 < num28)
					{
						foreach (KeyValuePair<int, int> item5 in testModLevel)
						{
							tmpModLevel[item5.Key] = item5.Value;
						}
						num28 -= num31;
						if (!platformSystem.IsTerrainReformed(platformSystem.GetReformType(num30)))
						{
							num27--;
						}
					}
					else
					{
						previewReform[num30] ^= 128;
					}
				}
				num29 = 1;
				for (int num32 = 0; num32 < previewReform.Length; num32++)
				{
					if (num32 >= reformOffsets2[num29])
					{
						num29++;
					}
					if (previewReform[num32] < 96 || previewReform[num32] >= 224)
					{
						continue;
					}
					if (num27 <= 0)
					{
						previewReform[num32] = byte.MaxValue;
						continue;
					}
					int costSandPoint6 = 0;
					int remSandPoint6 = 0;
					GetLatAndLngRadByReformOffset(num32 - reformOffsets2[num29 - 1], num29 - 1, out var lngRad6, out var latRad6);
					testModLevel.Clear();
					TryComputeFlattenTerrainReform(lngRad6, latRad6, ref costSandPoint6, ref remSandPoint6, testModLevel, out var _, radiusCoef);
					int num33 = (int)((double)costSandPoint6 / num23 - (double)remSandPoint6 * num23);
					if (num33 < num28)
					{
						foreach (KeyValuePair<int, int> item6 in testModLevel)
						{
							tmpModLevel[item6.Key] = item6.Value;
						}
						previewReform[num32] ^= 128;
						num28 -= num33;
						num27--;
					}
					else
					{
						previewReform[num32] = byte.MaxValue;
					}
				}
				foreach (KeyValuePair<int, byte> tmpRemovedDFGBaseRuinId4 in tmpRemovedDFGBaseRuinIds)
				{
					TryRemoveDFGBase(ruinPool2[tmpRemovedDFGBaseRuinId4.Key].pos, segment, latitudeCount, realRadius, platformSystem, out var testCostSandPoint2, out var testGetSandPoint2, out var testReformCnt2, ref testModLevel, radiusCoef);
					int num34 = (int)((double)testCostSandPoint2 / num23 - (double)testGetSandPoint2 * num23);
					if (num34 >= num28 || testReformCnt2 >= num27)
					{
						continue;
					}
					num28 -= num34;
					num27 -= testReformCnt2;
					SetPreviewReformsCircle(ruinPool2[tmpRemovedDFGBaseRuinId4.Key].pos, 11.25f, segment, latitudeCount, realRadius, platformSystem, tmpRemovedDFGBaseRuinId4.Value);
					foreach (KeyValuePair<int, int> item7 in testModLevel)
					{
						tmpModLevel[item7.Key] = item7.Value;
					}
				}
				int num35 = 0;
				for (int num36 = 0; num36 < previewReform.Length; num36++)
				{
					if (previewReform[num36] > 0 && previewReform[num36] < 254)
					{
						num35++;
					}
				}
				if (num35 == 0)
				{
					UIRealtimeTip.Popup(text);
					tmpModLevel.Clear();
					return true;
				}
				float num37 = 0f;
				float num38 = (float)num35 / (float)count2;
				for (int num39 = tmpReformIncTable.Length - 1; num39 >= 0; num39--)
				{
					float num40 = (float)tmpReformIncTable[num39] * num38 + num37;
					if (num40 < (float)tmpReformIncTable[num39])
					{
						tmpReformIncTable[num39] = Mathf.CeilToInt(num40 - 0.0001f);
					}
					num37 = num40 - (float)tmpReformIncTable[num39];
				}
				base.player.package.TakeTailItemsByIncTable(itemId, out count2, ref tmpReformIncTable);
				sandCount = num28 / 3;
				num22 = (int)(base.player.sandCount - sandCount);
				base.player.SetSandCount(sandCount, ESandSource.Reform);
			}
			else
			{
				sandCount -= num22;
				base.player.SetSandCount(sandCount, ESandSource.Reform);
				base.player.package.TakeTailItems(ref itemId, ref count, out var _);
			}
			if (count2 > 0)
			{
				UIRealtimeTip.Popup(text + "蓝图使用地基提示前缀".Translate() + count2 + ((num22 == 0) ? "" : (((num22 > 0) ? "蓝图使用沙土提示前缀".Translate() : "蓝图获得沙土提示前缀".Translate()) + Mathf.Abs(num22))), sound: false);
				VFAudio.Create("wipeout-dfbase", null, Vector3.zero, play: true, 0, -1, -1L);
			}
			if ((result & EBlueprintPasteResult.HasReform) > EBlueprintPasteResult.None)
			{
				uint[] array2 = blueprint.reformData?.customReformColors;
				if (array2 != null && usePalette)
				{
					MergePalette(array2, platformSystem);
				}
				else
				{
					for (int num41 = 0; num41 < previewReform.Length; num41++)
					{
						if (previewReform[num41] > 0 && previewReform[num41] < 254)
						{
							platformSystem.reformData[num41] = previewReform[num41];
						}
					}
				}
				hasPastedReform = true;
				Array.Clear(previewReform, 0, previewReform.Length);
			}
			else if ((result & EBlueprintPasteResult.BuildingNeedReform) > EBlueprintPasteResult.None)
			{
				foreach (int reformGridId in reformGridIds)
				{
					int reformIndex3 = platformSystem.GetReformIndex(reformGridId >> 16, reformGridId & 0xFFFF);
					if (reformIndex3 >= 0)
					{
						platformSystem.SetReformType(reformIndex3, type);
						platformSystem.SetReformColor(reformIndex3, color);
					}
				}
			}
			EnemyDFGroundSystem enemySystem = factory.enemySystem;
			foreach (KeyValuePair<int, byte> tmpRemovedDFGBaseRuinId5 in tmpRemovedDFGBaseRuinIds)
			{
				enemySystem.RemoveBasePit(tmpRemovedDFGBaseRuinId5.Key);
			}
			bool levelized = planet.levelized;
			int num42 = (int)(planet.realRadius * 100f + 20f) - 60;
			ushort[] heightData = data.heightData;
			foreach (KeyValuePair<int, int> item8 in tmpModLevel)
			{
				if (item8.Value <= 0)
				{
					continue;
				}
				if (levelized)
				{
					if (heightData[item8.Key] >= num42)
					{
						if (data.GetModLevel(item8.Key) < 3)
						{
							data.SetModPlane(item8.Key, 0);
						}
						planet.AddHeightMapModLevel(item8.Key, item8.Value - data.GetModLevel(item8.Key));
					}
				}
				else
				{
					planet.AddHeightMapModLevel(item8.Key, item8.Value - data.GetModLevel(item8.Key));
				}
			}
			bool flag = planet.UpdateDirtyMeshes();
			if (GameMain.isRunning && flag)
			{
				factory.RenderLocalPlanetHeightmap();
			}
			if (flag)
			{
				PlanetAlgorithm.CalcLandPercent(planet);
			}
			VegeData[] vegePool = factory.vegePool;
			int vegeCursor = factory.vegeCursor;
			for (int num43 = 1; num43 < vegeCursor; num43++)
			{
				if (vegePool[num43].id == num43 && vegePool[num43].protoId < 9999)
				{
					int key = data.QueryIndex(vegePool[num43].pos);
					if (tmpModLevel.TryGetValue(key, out var value) && value >= 3)
					{
						factory.RemoveVegeWithComponents(num43);
					}
				}
			}
			if (planet.waterItemId == -1)
			{
				PowerSystem powerSystem = factory.powerSystem;
				PowerGeneratorComponent[] genPool = powerSystem.genPool;
				int genCursor = powerSystem.genCursor;
				EntityData[] entityPool = factory.entityPool;
				for (int num44 = 1; num44 < genCursor; num44++)
				{
					ref PowerGeneratorComponent reference = ref genPool[num44];
					if (reference.id == num44 && reference.geothermal && reference.entityId > 0)
					{
						reference.gthStrength = powerSystem.CalculateGeothermalStrength(entityPool[reference.entityId].pos, entityPool[reference.entityId].rot, reference.baseRuinId);
					}
				}
			}
			VeinData[] veinPool = factory.veinPool;
			int veinCursor = factory.veinCursor;
			float num45 = planet.realRadius - 50f;
			float num46 = num45 + 5f;
			bool buryVeins = reformTool.buryVeins;
			PlanetPhysics physics = planet.physics;
			bool flag2 = false;
			ObjectPool<DFGBaseComponent> bases = factory.enemySystem.bases;
			EnemyData[] enemyPool = factory.enemyPool;
			int cursor = bases.cursor;
			NearColliderLogic nearColliderLogic = planet.physics.nearColliderLogic;
			for (int num47 = 1; num47 < veinCursor; num47++)
			{
				ref VeinData reference2 = ref veinPool[num47];
				if (reference2.id != num47)
				{
					continue;
				}
				ref Vector3 pos = ref reference2.pos;
				float magnitude = pos.magnitude;
				Vector3 vector = pos / magnitude;
				int colliderId = reference2.colliderId;
				ColliderData colliderData = physics.GetColliderData(colliderId);
				bool flag3 = magnitude < num46;
				bool flag4 = flag3;
				int key2 = data.QueryIndex(pos);
				if (tmpModLevel.TryGetValue(key2, out var value2) && value2 >= 3)
				{
					if (buryVeins)
					{
						flag4 = true;
					}
					else
					{
						Vector3 vector2 = vector * planet.realRadius;
						int num48 = nearColliderLogic.GetEntitiesInAreaWhenReformNonAlloc(vector2, colliderData.radius, ref tmp_entity_ids);
						for (int num49 = 1; num49 < cursor; num49++)
						{
							DFGBaseComponent dFGBaseComponent = bases[num49];
							if (dFGBaseComponent != null && dFGBaseComponent.id == num49 && (vector2 - (Vector3)enemyPool[dFGBaseComponent.enemyId].pos).sqrMagnitude < 136.5625f)
							{
								num48++;
								break;
							}
						}
						flag4 = ((num48 != 0) ? true : false);
					}
				}
				if (flag3 && flag4)
				{
					continue;
				}
				float num50 = (flag4 ? num45 : (data.QueryModifiedHeight(pos) - 0.13f));
				Vector3 pos2 = colliderData.pos.normalized * (num50 + 0.4f);
				int num51 = colliderId >> 20;
				colliderId &= 0xFFFFF;
				physics.colChunks[num51].colliderPool[colliderId].pos = pos2;
				pos = vector * num50;
				physics.SetPlanetPhysicsColliderDirty();
				if (Mathf.Abs(magnitude - num50) > 0.1f)
				{
					Quaternion rot = Maths.SphericalRotation(pos, UnityEngine.Random.value * 360f);
					GameMain.gpuiManager.AlterModel(reference2.modelIndex, reference2.modelId, num47, pos, rot, setBuffer: false);
				}
				else
				{
					GameMain.gpuiManager.AlterModel(reference2.modelIndex, reference2.modelId, num47, pos, setBuffer: false);
				}
				VeinProto veinProto = LDB.veins.Select((int)veinPool[num47].type);
				if (veinProto != null)
				{
					if (veinPool[num47].minerId0 > 0)
					{
						GameMain.gpuiManager.AlterModel(veinProto.MinerBaseModelIndex, reference2.minerBaseModelId, reference2.minerId0, vector * (num50 + 0.1f), setBuffer: false);
						GameMain.gpuiManager.AlterModel(veinProto.MinerCircleModelIndex, reference2.minerCircleModelId0, reference2.minerId0, vector * (num50 + 0.4f), setBuffer: false);
					}
					if (veinPool[num47].minerId1 > 0)
					{
						GameMain.gpuiManager.AlterModel(veinProto.MinerCircleModelIndex, reference2.minerCircleModelId1, reference2.minerId1, vector * (num50 + 0.6f), setBuffer: false);
					}
					if (veinPool[num47].minerId2 > 0)
					{
						GameMain.gpuiManager.AlterModel(veinProto.MinerCircleModelIndex, reference2.minerCircleModelId2, reference2.minerId2, vector * (num50 + 0.8f), setBuffer: false);
					}
					if (veinPool[num47].minerId3 > 0)
					{
						GameMain.gpuiManager.AlterModel(veinProto.MinerCircleModelIndex, reference2.minerCircleModelId3, reference2.minerId3, vector * (num50 + 1f), setBuffer: false);
					}
				}
				if (flag4 ^ flag3)
				{
					flag2 = true;
				}
			}
			if (GameMain.gameScenario != null && flag2)
			{
				GameMain.gameScenario.NotifyOnVeinReformed(buryVeins ? 1 : 2);
			}
			GameMain.gpuiManager.SyncAllGPUBuffer();
			ClearReformData();
			return true;
		}
		UIRealtimeTip.Popup("物品不足".Translate(), sound: true, 1);
		tmpModLevel.Clear();
		return false;
	}

	private void SetPreviewReformsCircle(Vector3 pos, float radius, int segment, int latitudeWidth, float planetRadius, PlatformSystem platform, byte data)
	{
		Vector3 normalized = pos.normalized;
		float num = radius * radius;
		int num2 = (int)(3f * radius);
		float num3 = Mathf.Asin(normalized.y);
		float num4 = Mathf.Atan2(normalized.x, 0f - normalized.z);
		float num5 = num3 / (MathF.PI * 2f) * (float)segment;
		int num6 = PlatformSystem.DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num5)), segment);
		float num7 = num4 / (MathF.PI * 2f) * (float)num6;
		float num8 = Mathf.Round(num5 * 10f);
		float num9 = Mathf.Round(num7 * 10f);
		float num10 = Mathf.Abs(num8);
		float num11 = Mathf.Abs(num9);
		int num12 = num2 % 2;
		if (num10 % 2f != (float)num12)
		{
			num5 = Mathf.Abs(num5);
			num10 = Mathf.FloorToInt(num5 * 10f);
			if (num10 % 2f != (float)num12)
			{
				num10 += 1f;
			}
		}
		num10 = ((num8 >= 0f) ? num10 : (0f - num10));
		if (num11 % 2f != (float)num12)
		{
			num7 = Mathf.Abs(num7);
			num11 = Mathf.FloorToInt(num7 * 10f);
			if (num11 % 2f != (float)num12)
			{
				num11 += 1f;
			}
		}
		num11 = ((num9 >= 0f) ? num11 : (0f - num11));
		int num13 = 1 - num2;
		int num14 = 1 - num2;
		int num15 = 0;
		float num16 = latitudeWidth / 10;
		for (int i = 0; i < num2 * num2; i++)
		{
			num15++;
			num5 = (num10 + (float)num13) / 10f;
			int num17 = num14;
			num7 = (num11 + (float)num14) / 10f;
			num14 += 2;
			if (num15 % num2 == 0)
			{
				num14 = 1 - num2;
				num13 += 2;
			}
			if (!(num5 >= num16) && !(num5 <= 0f - num16))
			{
				int num18 = PlatformSystem.DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num5)), segment);
				if (num6 != num18)
				{
					num7 = (num11 * ((float)num18 / (float)num6) + (float)num17) / 10f;
				}
				num3 = num5 / (float)segment * (MathF.PI * 2f);
				num4 = num7 / (float)num18 * (MathF.PI * 2f);
				float num19 = Mathf.Cos(num3);
				if (!((new Vector3(num19 * Mathf.Sin(num4), Mathf.Sin(num3), num19 * (0f - Mathf.Cos(num4))) * planetRadius - pos).sqrMagnitude > num))
				{
					int reformIndexForSegment = platform.GetReformIndexForSegment(num5, num7);
					previewReform[reformIndexForSegment] = data;
				}
			}
		}
	}

	private void TryRemoveDFGBase(Vector3 pos, int segment, int latitudeWidth, float planetRadius, PlatformSystem platform, out int testCostSandPoint, out int testGetSandPoint, out int testReformCnt, ref Dictionary<int, int> modLevel, float radiusCoef)
	{
		testReformCnt = 0;
		testCostSandPoint = 300000;
		testGetSandPoint = 0;
		Vector3 normalized = pos.normalized;
		float num = Mathf.Asin(normalized.y);
		float num2 = Mathf.Atan2(normalized.x, 0f - normalized.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment;
		int num4 = PlatformSystem.DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num3)), segment);
		float num5 = num2 / (MathF.PI * 2f) * (float)num4;
		float num6 = Mathf.Round(num3 * 10f);
		float num7 = Mathf.Round(num5 * 10f);
		float num8 = Mathf.Abs(num6);
		float num9 = Mathf.Abs(num7);
		int num10 = 1;
		if (num8 % 2f != (float)num10)
		{
			num3 = Mathf.Abs(num3);
			num8 = Mathf.FloorToInt(num3 * 10f);
			if (num8 % 2f != (float)num10)
			{
				num8 += 1f;
			}
		}
		num8 = ((num6 >= 0f) ? num8 : (0f - num8));
		if (num9 % 2f != (float)num10)
		{
			num5 = Mathf.Abs(num5);
			num9 = Mathf.FloorToInt(num5 * 10f);
			if (num9 % 2f != (float)num10)
			{
				num9 += 1f;
			}
		}
		num9 = ((num7 >= 0f) ? num9 : (0f - num9));
		int num11 = -32;
		int num12 = -32;
		int num13 = 0;
		float num14 = latitudeWidth / 10;
		if (modLevel == null)
		{
			modLevel = new Dictionary<int, int>();
		}
		else
		{
			modLevel.Clear();
		}
		for (int i = 0; i < 1089; i++)
		{
			num13++;
			num3 = (num8 + (float)num11) / 10f;
			int num15 = num12;
			num5 = (num9 + (float)num12) / 10f;
			num12 += 2;
			if (num13 % 33 == 0)
			{
				num12 = -32;
				num11 += 2;
			}
			if (num3 >= num14 || num3 <= 0f - num14)
			{
				continue;
			}
			int num16 = PlatformSystem.DetermineLongitudeSegmentCount(Mathf.FloorToInt(Mathf.Abs(num3)), segment);
			if (num4 != num16)
			{
				num5 = (num9 * ((float)num16 / (float)num4) + (float)num15) / 10f;
			}
			num = num3 / (float)segment * (MathF.PI * 2f);
			num2 = num5 / (float)num16 * (MathF.PI * 2f);
			float num17 = Mathf.Cos(num);
			if (!((new Vector3(num17 * Mathf.Sin(num2), Mathf.Sin(num), num17 * (0f - Mathf.Cos(num2))) * planetRadius - pos).sqrMagnitude > 126.5625f))
			{
				int reformIndexForSegment = platform.GetReformIndexForSegment(num3, num5);
				if ((platform.reformData[reformIndexForSegment] & 0xE0) == 0)
				{
					testReformCnt++;
				}
				TryComputeFlattenTerrainReform(num2, num, ref testCostSandPoint, ref testGetSandPoint, modLevel, out var _, radiusCoef);
			}
		}
	}

	private void MergePalette(uint[] customColor, PlatformSystem platform)
	{
		int num = customColor.Length;
		Color[] reformCustomColors = platform.reformCustomColors;
		uint customReformColorMask = blueprint.reformData.customReformColorMask;
		if (tmp_reform_color_index == null)
		{
			tmp_reform_color_index = new byte[32];
		}
		for (int i = 0; i < tmp_reform_color_index.Length; i++)
		{
			tmp_reform_color_index[i] = (byte)i;
		}
		uint num2 = 0u;
		byte[] reformData = platform.reformData;
		int num3 = reformData.Length;
		for (int j = 0; j < num3; j++)
		{
			int num4 = reformData[j] >> 5;
			if (num4 > 0 && num4 != 7)
			{
				num2 |= (uint)(1 << (reformData[j] & 0x1F));
			}
		}
		for (int k = 0; k < num; k++)
		{
			if ((customReformColorMask & (1 << k + 16)) == 0L)
			{
				continue;
			}
			uint num5 = customColor[k];
			Color32 color = new Color32((byte)(num5 >> 24), (byte)(num5 >> 16), (byte)(num5 >> 8), (byte)num5);
			for (int l = 0; l < 16; l++)
			{
				if (color == reformCustomColors[l])
				{
					if (tmp_reform_color_index[l + 16] == l && customColor[l] != num5)
					{
						tmp_reform_color_index[l + 16] = (byte)(k + 16);
					}
					tmp_reform_color_index[k + 16] = (byte)(l + 16);
					num2 |= (uint)(1 << l + 16);
					break;
				}
			}
		}
		for (int m = 16; m < 32; m++)
		{
			if ((customReformColorMask & (1 << m)) == 0L)
			{
				continue;
			}
			uint num6 = customColor[m - 16];
			Color32 color2 = new Color32((byte)(num6 >> 24), (byte)(num6 >> 16), (byte)(num6 >> 8), (byte)num6);
			if (!(reformCustomColors[tmp_reform_color_index[m] - 16] != color2))
			{
				continue;
			}
			for (int n = 16; n < 32; n++)
			{
				if ((num2 & (uint)(1 << n)) == 0 && reformCustomColors[n - 16] == Color.white)
				{
					tmp_reform_color_index[m] = (byte)n;
					reformCustomColors[n - 16] = new Color32((byte)(num6 >> 24), (byte)(num6 >> 16), (byte)(num6 >> 8), (byte)num6);
					break;
				}
			}
			if (!(reformCustomColors[tmp_reform_color_index[m] - 16] != color2))
			{
				continue;
			}
			for (int num7 = 16; num7 < 32; num7++)
			{
				if ((num2 & (uint)(1 << num7)) == 0)
				{
					tmp_reform_color_index[m] = (byte)num7;
					reformCustomColors[num7 - 16] = new Color32((byte)(num6 >> 24), (byte)(num6 >> 16), (byte)(num6 >> 8), (byte)num6);
					break;
				}
			}
		}
		for (int num8 = 16; num8 < previewReformColors.Length; num8++)
		{
			if ((customReformColorMask & (1 << num8)) != 0L)
			{
				uint num9 = customColor[num8 - 16];
				reformCustomColors[tmp_reform_color_index[num8] - 16] = new Color32((byte)(num9 >> 24), (byte)(num9 >> 16), (byte)(num9 >> 8), (byte)num9);
			}
		}
		for (int num10 = 0; num10 < previewReform.Length; num10++)
		{
			if (previewReform[num10] > 0 && previewReform[num10] < 254)
			{
				int num11 = previewReform[num10] & 0x1F;
				platform.reformData[num10] = (byte)((previewReform[num10] & 0xE0) | tmp_reform_color_index[num11]);
			}
		}
		platform.RefreshColorsTexture();
	}

	private void GetLatAndLngRadByGridId(int gridId, out float lngRad, out float latRad)
	{
		float num = gridId & 0xFFFF;
		num = ((num >= (float)(latitudeCount / 2)) ? ((float)(latitudeCount / 2) - num - 0.5f) : (num + 0.5f));
		latRad = num * (MathF.PI * 2f) / (float)segment / 5f;
		int num2 = PlanetGrid.DetermineLongitudeSegmentCount(Mathf.Abs((int)num / 5), segment);
		int num3 = gridId >> 16;
		lngRad = ((num3 >= num2 * 5 / 2) ? ((float)(num2 * 5 / 2 - num3) - 0.5f) : ((float)num3 + 0.5f)) * (MathF.PI * 2f) / (float)num2 / 5f;
	}

	private void GetLatAndLngRadByReformOffset(int offsetX, int offsetY, out float lngRad, out float latRad)
	{
		float num = ((offsetY >= latitudeCount / 2) ? ((float)(latitudeCount / 2 - offsetY) - 0.5f) : ((float)offsetY + 0.5f));
		latRad = num * (MathF.PI * 2f) / (float)segment / 5f;
		int num2 = PlanetGrid.DetermineLongitudeSegmentCount(Mathf.Abs((int)num / 5), segment);
		float num3 = offsetX;
		lngRad = ((num3 >= (float)(num2 * 5 / 2)) ? ((float)(num2 * 5 / 2) - num3 - 0.5f) : (num3 + 0.5f)) * (MathF.PI * 2f) / (float)num2 / 5f;
	}

	private void TryComputeFlattenTerrainReformOnOrigin(float lngRad, float latRad, ref int costSandPoint, ref int remSandPoint, Dictionary<int, int> targetModLevel, out bool hasDepression, float radiusCoef = 1f)
	{
		hasDepression = false;
		float realRadius = planet.realRadius;
		float num = Mathf.Sin(latRad) * realRadius;
		int num2 = Mathf.RoundToInt((realRadius + 0.2f) * 100f);
		float num3 = Mathf.Cos(latRad);
		float num4 = num3 * Mathf.Sin(lngRad) * realRadius;
		float num5 = (0f - num3) * Mathf.Cos(lngRad) * realRadius;
		if (reformPositions == null)
		{
			reformPositions = new Vector3[4];
		}
		reformPositions[0] = new Vector3(num4, num, num5);
		reformPosCursor = 1;
		PlanetRawData data = planet.data;
		Vector3[] vertices = data.vertices;
		ushort[] heightData = data.heightData;
		float f = ((float)(int)heightData[data.QueryIndex(reformPositions[0])] - planet.realRadius * 100f + 20f) * 0.02f;
		f = Mathf.Min(9f, Mathf.Abs(f));
		float num6 = 3f + f;
		float num7 = num6 * num6;
		float num8 = 0.4444444f * radiusCoef;
		float num9 = 0.1111111f * radiusCoef;
		float num10 = 8f + num7 * num8 * num8;
		int num11 = Mathf.CeilToInt(Mathf.Sqrt(num10) / 1.4f + 0.01f);
		int stride = data.stride;
		int dataLength = data.dataLength;
		if (num4 * num4 < num10)
		{
			float x = ((num4 > 0f) ? (-0.0001f) : 0.0001f);
			reformPositions[reformPosCursor++] = new Vector3(x, num, num5).normalized * realRadius;
			if (num5 * num5 < num10)
			{
				float z = ((num5 > 0f) ? (-0.0001f) : 0.0001f);
				reformPositions[reformPosCursor++] = new Vector3(num4, num, z).normalized * realRadius;
				reformPositions[reformPosCursor++] = new Vector3(x, num, z).normalized * realRadius;
			}
		}
		else if (num5 * num5 < num10)
		{
			reformPositions[reformPosCursor++] = new Vector3(num4, num, (num5 > 0f) ? (-0.0001f) : 0.0001f).normalized * realRadius;
		}
		num4 /= realRadius;
		num /= realRadius;
		num5 /= realRadius;
		num10 /= realRadius * realRadius;
		num7 /= realRadius * realRadius;
		for (int i = 0; i < reformPosCursor; i++)
		{
			int num12 = data.QueryIndex(reformPositions[i]);
			if (i == 0 && num2 - heightData[num12] > 45)
			{
				hasDepression = true;
			}
			for (int j = -num11; j <= num11; j++)
			{
				int num13 = num12 + j * stride;
				if (num13 < 0 || num13 >= dataLength)
				{
					continue;
				}
				for (int k = -num11; k <= num11; k++)
				{
					int num14 = num13 + k;
					if ((uint)num14 >= dataLength || (targetModLevel.TryGetValue(num14, out var value) && value >= 3))
					{
						continue;
					}
					float num15 = vertices[num14].x - num4;
					float num16 = vertices[num14].y - num;
					float num17 = vertices[num14].z - num5;
					float num18 = num15 * num15 + num16 * num16 + num17 * num17;
					if (!(num18 < num10))
					{
						continue;
					}
					int num19;
					if (num18 <= 0.0002f)
					{
						num19 = 3;
					}
					else
					{
						num18 -= 0.0002f;
						if (num18 > num7)
						{
							continue;
						}
						float num20 = num18 / num7;
						if (num20 <= num9)
						{
							num19 = 2;
						}
						else
						{
							if (!(num20 <= num8))
							{
								continue;
							}
							num19 = 1;
						}
					}
					int num21 = num2 - heightData[num14];
					int value2;
					int num22 = ((value > 0) ? value : (tmpModLevel.TryGetValue(num14, out value2) ? value2 : data.GetModLevel(num14)));
					if (num19 < 3 && (num19 <= value || num19 <= num22))
					{
						continue;
					}
					targetModLevel[num14] = num19;
					int num23 = num19 - num22;
					if (num23 > 0)
					{
						if (num21 < 0)
						{
							remSandPoint -= num23 * num21 * 2;
						}
						else
						{
							costSandPoint += num23 * num21;
						}
					}
				}
			}
		}
	}

	private void TryComputeFlattenTerrainReform(float lngRad, float latRad, ref int costSandPoint, ref int remSandPoint, Dictionary<int, int> targetModLevel, out bool hasDepression, float radiusCoef = 1f)
	{
		hasDepression = false;
		float realRadius = planet.realRadius;
		float num = Mathf.Sin(latRad) * realRadius;
		int num2 = Mathf.RoundToInt((realRadius + 0.2f) * 100f);
		float num3 = Mathf.Cos(latRad);
		float num4 = num3 * Mathf.Sin(lngRad) * realRadius;
		float num5 = (0f - num3) * Mathf.Cos(lngRad) * realRadius;
		if (reformPositions == null)
		{
			reformPositions = new Vector3[4];
		}
		reformPositions[0] = new Vector3(num4, num, num5);
		reformPosCursor = 1;
		PlanetRawData data = planet.data;
		Vector3[] vertices = data.vertices;
		ushort[] heightData = data.heightData;
		float f = ((float)(int)heightData[data.QueryIndex(reformPositions[0])] - planet.realRadius * 100f + 20f) * 0.02f;
		f = Mathf.Min(9f, Mathf.Abs(f));
		float num6 = 3f + f;
		float num7 = num6 * num6;
		float num8 = 0.4444444f * radiusCoef;
		float num9 = 0.1111111f * radiusCoef;
		float num10 = 8f + num7 * num8 * num8;
		int num11 = Mathf.CeilToInt(Mathf.Sqrt(num10) / 1.4f + 0.01f);
		int stride = data.stride;
		int dataLength = data.dataLength;
		if (num4 * num4 < num10)
		{
			float x = ((num4 > 0f) ? (-0.0001f) : 0.0001f);
			reformPositions[reformPosCursor++] = new Vector3(x, num, num5).normalized * realRadius;
			if (num5 * num5 < num10)
			{
				float z = ((num5 > 0f) ? (-0.0001f) : 0.0001f);
				reformPositions[reformPosCursor++] = new Vector3(num4, num, z).normalized * realRadius;
				reformPositions[reformPosCursor++] = new Vector3(x, num, z).normalized * realRadius;
			}
		}
		else if (num5 * num5 < num10)
		{
			reformPositions[reformPosCursor++] = new Vector3(num4, num, (num5 > 0f) ? (-0.0001f) : 0.0001f).normalized * realRadius;
		}
		num4 /= realRadius;
		num /= realRadius;
		num5 /= realRadius;
		num10 /= realRadius * realRadius;
		num7 /= realRadius * realRadius;
		for (int i = 0; i < reformPosCursor; i++)
		{
			int num12 = data.QueryIndex(reformPositions[i]);
			for (int j = -num11; j <= num11; j++)
			{
				int num13 = num12 + j * stride;
				if (num13 < 0 || num13 >= dataLength)
				{
					continue;
				}
				for (int k = -num11; k <= num11; k++)
				{
					int num14 = num13 + k;
					if ((uint)num14 >= dataLength || (targetModLevel.TryGetValue(num14, out var value) && value >= 3))
					{
						continue;
					}
					float num15 = vertices[num14].x - num4;
					float num16 = vertices[num14].y - num;
					float num17 = vertices[num14].z - num5;
					float num18 = num15 * num15 + num16 * num16 + num17 * num17;
					if (!(num18 < num10))
					{
						continue;
					}
					int num19;
					if (num18 <= 0.0002f)
					{
						num19 = 3;
					}
					else
					{
						num18 -= 0.0002f;
						if (num18 > num7)
						{
							continue;
						}
						float num20 = num18 / num7;
						if (num20 <= num9)
						{
							num19 = 2;
						}
						else
						{
							if (!(num20 <= num8))
							{
								continue;
							}
							num19 = 1;
						}
					}
					int value2;
					int num21 = ((value > 0) ? value : (tmpModLevel.TryGetValue(num14, out value2) ? value2 : data.GetModLevel(num14)));
					if (num19 < 3 && (num19 <= value || num19 <= num21))
					{
						continue;
					}
					targetModLevel[num14] = num19;
					int num22 = num19 - num21;
					if (num22 <= 0)
					{
						continue;
					}
					int num23 = num2 - heightData[num14];
					if (num23 < 0)
					{
						remSandPoint -= num22 * num23 * 2;
						continue;
					}
					costSandPoint += num22 * num23;
					if (num23 > 45 && num19 == 3)
					{
						hasDepression = true;
					}
				}
			}
		}
	}

	private void ComputeFlattenTerrainReform(float lngRad, float latRad, ref int costSandPoint, ref int remSandPoint, float radiusCoef = 1f)
	{
		float realRadius = planet.realRadius;
		float num = Mathf.Sin(latRad) * realRadius;
		int num2 = Mathf.RoundToInt((realRadius + 0.2f) * 100f);
		float num3 = Mathf.Cos(latRad);
		float num4 = num3 * Mathf.Sin(lngRad) * realRadius;
		float num5 = (0f - num3) * Mathf.Cos(lngRad) * realRadius;
		if (reformPositions == null)
		{
			reformPositions = new Vector3[4];
		}
		reformPositions[0] = new Vector3(num4, num, num5);
		reformPosCursor = 1;
		PlanetRawData data = planet.data;
		Vector3[] vertices = data.vertices;
		ushort[] heightData = data.heightData;
		float f = ((float)(int)heightData[data.QueryIndex(reformPositions[0])] - planet.realRadius * 100f + 20f) * 0.02f;
		f = Mathf.Min(9f, Mathf.Abs(f));
		float num6 = 3f + f;
		float num7 = num6 * num6;
		float num8 = 0.4444444f * radiusCoef;
		float num9 = 0.1111111f * radiusCoef;
		float num10 = 8f + num7 * num8 * num8;
		int num11 = Mathf.CeilToInt(Mathf.Sqrt(num10) / 1.4f + 0.01f);
		int stride = data.stride;
		int dataLength = data.dataLength;
		if (num4 * num4 < num10)
		{
			float x = ((num4 > 0f) ? (-0.0001f) : 0.0001f);
			reformPositions[reformPosCursor++] = new Vector3(x, num, num5).normalized * realRadius;
			if (num5 * num5 < num10)
			{
				float z = ((num5 > 0f) ? (-0.0001f) : 0.0001f);
				reformPositions[reformPosCursor++] = new Vector3(num4, num, z).normalized * realRadius;
				reformPositions[reformPosCursor++] = new Vector3(x, num, z).normalized * realRadius;
			}
		}
		else if (num5 * num5 < num10)
		{
			reformPositions[reformPosCursor++] = new Vector3(num4, num, (num5 > 0f) ? (-0.0001f) : 0.0001f).normalized * realRadius;
		}
		num4 /= realRadius;
		num /= realRadius;
		num5 /= realRadius;
		num10 /= realRadius * realRadius;
		num7 /= realRadius * realRadius;
		for (int i = 0; i < reformPosCursor; i++)
		{
			int num12 = data.QueryIndex(reformPositions[i]);
			for (int j = -num11; j <= num11; j++)
			{
				int num13 = num12 + j * stride;
				if (num13 < 0 || num13 >= dataLength)
				{
					continue;
				}
				for (int k = -num11; k <= num11; k++)
				{
					int num14 = num13 + k;
					if ((uint)num14 >= dataLength || (tmpModLevel.TryGetValue(num14, out var value) && value >= 3))
					{
						continue;
					}
					float num15 = vertices[num14].x - num4;
					float num16 = vertices[num14].y - num;
					float num17 = vertices[num14].z - num5;
					float num18 = num15 * num15 + num16 * num16 + num17 * num17;
					if (!(num18 < num10))
					{
						continue;
					}
					int num19;
					if (num18 <= 0.0002f)
					{
						num19 = 3;
					}
					else
					{
						num18 -= 0.0002f;
						if (num18 > num7)
						{
							continue;
						}
						float num20 = num18 / num7;
						if (num20 <= num9)
						{
							num19 = 2;
						}
						else
						{
							if (!(num20 <= num8))
							{
								continue;
							}
							num19 = 1;
						}
					}
					int num21 = ((value > 0) ? value : data.GetModLevel(num14));
					if (num19 < 3 && (num19 <= value || num19 <= num21))
					{
						continue;
					}
					tmpModLevel[num14] = num19;
					int num22 = num19 - num21;
					if (num22 > 0)
					{
						int num23 = num2 - heightData[num14];
						if (num23 < 0)
						{
							remSandPoint -= num22 * num23 * 2;
						}
						else
						{
							costSandPoint += num22 * num23;
						}
					}
				}
			}
		}
	}

	private void ComputeReform(BuildPreview bp)
	{
		float num = float.MaxValue;
		float num2 = float.MaxValue;
		float num3 = float.MinValue;
		float num4 = float.MinValue;
		int num5 = bp.desc.landPoints.Length;
		Vector3[] landPoints = bp.desc.landPoints;
		if (num5 == 0)
		{
			return;
		}
		for (int i = 0; i < num5; i++)
		{
			float x = landPoints[i].x;
			float z = landPoints[i].z;
			if (x < num)
			{
				num = x;
			}
			if (z < num2)
			{
				num2 = z;
			}
			if (x > num3)
			{
				num3 = x;
			}
			if (z > num4)
			{
				num4 = z;
			}
		}
		float num6 = (num3 - num) / (float)(int)((num3 - num) / 4f + 1f);
		if (num6 < 0.1f)
		{
			num6 = 0.1f;
		}
		float num7 = (num4 - num2) / (float)(int)((num4 - num2) / 4f + 1f);
		if (num7 < 0.1f)
		{
			num7 = 0.1f;
		}
		if (bp.item.ID == 2306)
		{
			num2 = num4;
		}
		float num8 = num3 + 0.0001f;
		float num9 = num4 + 0.0001f;
		Vector3 vector = default(Vector3);
		Vector3 lpos = bp.lpos;
		Quaternion lrot = bp.lrot;
		for (float num10 = num; num10 < num8; num10 += num6)
		{
			for (float num11 = num2; num11 < num9; num11 += num7)
			{
				vector.x = num10;
				vector.z = num11;
				AddReformGridId((lpos + lrot * vector).normalized);
			}
		}
	}

	private void AddReformGridId(Vector3 posNormal)
	{
		float num = Mathf.Asin(Mathf.Clamp(posNormal.y, -0.99999f, 0.99999f));
		float num2 = Mathf.Atan2(posNormal.x, 0f - posNormal.z);
		float num3 = num / (MathF.PI * 2f) * (float)segment * 5f;
		int num4 = latitudeCount / 2;
		int num5 = PlanetGrid.DetermineLongitudeSegmentCount((int)Mathf.Abs(num3 / 5f), segment);
		float num6 = num2 / (MathF.PI * 2f) * (float)num5 * 5f;
		int num7 = num5 * 5 / 2;
		int num8 = (int)((num3 >= 0f) ? num3 : ((float)num4 - num3));
		if (num6 > (float)num7)
		{
			num6 = num6 - (float)(num5 * 5) - 1f;
		}
		else if (num6 < (float)(-num7))
		{
			num6 = (float)(num5 * 5) + num6 + 1f;
		}
		int num9 = (int)((num6 >= 0f) ? num6 : ((float)num7 - num6));
		if ((num9 + num8 + (((num7 - 1 - num9) * (num4 - 1 - num8) < 0) ? 1 : 0)) % 2 == 0)
		{
			float num10 = num6 - ((num6 > 0f) ? ((float)(int)num6) : (Mathf.Ceil(num6) - 1f));
			if (num10 < 0.8f)
			{
				int item = (((num9 < num7) ? ((num9 == 0) ? num7 : (num9 - 1)) : ((num9 == 2 * num7 - 1) ? (num7 - 1) : (num9 + 1))) << 16) | num8;
				if (!reformGridIds.Contains(item))
				{
					reformGridIds.Add(item);
				}
			}
			if (num10 > 0.2f)
			{
				int item2 = (((num9 >= num7) ? ((num9 != num7) ? (num9 - 1) : 0) : ((num9 == num7 - 1) ? (2 * num7 - 1) : (num9 + 1))) << 16) | num8;
				if (!reformGridIds.Contains(item2))
				{
					reformGridIds.Add(item2);
				}
			}
		}
		else
		{
			int item3 = (num9 << 16) | num8;
			if (!reformGridIds.Contains(item3))
			{
				reformGridIds.Add(item3);
			}
		}
	}

	private void CalculateReformData()
	{
		int costSandPoint = 0;
		int remSandPoint = 0;
		estReformCount = 0;
		int num = 0;
		float num2 = 1f;
		result &= ~(EBlueprintPasteResult.HasReform | EBlueprintPasteResult.BuildingNeedReform);
		if (tmpModLevel == null)
		{
			tmpModLevel = new Dictionary<int, int>();
		}
		if (useReforms && !hasPastedReform)
		{
			BPReformData reformData = blueprint.reformData;
			if (reformData != null && reformData.rects?.Length > 0)
			{
				if (previewReform == null)
				{
					return;
				}
				int num3 = dotsCursor * blueprint.reformData.reformCount;
				num2 = ((num3 < 100) ? 1f : ((num3 >= 1000) ? 0.3f : 0.6f));
				PlatformSystem platformSystem = factory.platformSystem;
				platformSystem.EnsureReformData();
				int[] reformOffsets = platformSystem.reformOffsets;
				int num4 = 1;
				_ = platformSystem.reformData;
				HashSet<int> removableDFGBaseRuinIds = factory.GetRemovableDFGBaseRuinIds();
				RuinData[] ruinPool = factory.ruinPool;
				if (tmpRemovedDFGBaseRuinIds == null)
				{
					tmpRemovedDFGBaseRuinIds = new Dictionary<int, byte>(4);
				}
				else
				{
					tmpRemovedDFGBaseRuinIds.Clear();
				}
				if (testModLevel == null)
				{
					testModLevel = new Dictionary<int, int>();
				}
				else
				{
					testModLevel.Clear();
				}
				foreach (int item in removableDFGBaseRuinIds)
				{
					Vector3 normalized = ruinPool[item].pos.normalized;
					float num5 = Mathf.Asin(Mathf.Clamp(normalized.y, -0.99999f, 0.99999f));
					float num6 = Mathf.Atan2(normalized.x, 0f - normalized.z);
					float num7 = num5 / (MathF.PI * 2f) * (float)segment * 5f;
					int num8 = latitudeCount / 2;
					int num9 = PlanetGrid.DetermineLongitudeSegmentCount((int)Mathf.Abs(num7 / 5f), segment);
					float num10 = num6 / (MathF.PI * 2f) * (float)num9 * 5f;
					int num11 = num9 * 5 / 2;
					int y = (int)((num7 >= 0f) ? num7 : ((float)num8 - num7));
					if (num10 > (float)num11)
					{
						num10 = num10 - (float)(num9 * 5) - 1f;
					}
					else if (num10 < (float)(-num11))
					{
						num10 = (float)(num9 * 5) + num10 + 1f;
					}
					int x = (int)((num10 >= 0f) ? num10 : ((float)num11 - num10));
					int reformIndex = platformSystem.GetReformIndex(x, y);
					if (previewReform[reformIndex] > 0 && previewReform[reformIndex] < 254)
					{
						costSandPoint += 300000;
						tmpRemovedDFGBaseRuinIds[item] = previewReform[reformIndex];
					}
				}
				if (reformFillOnly)
				{
					float realRadius = planet.realRadius;
					costSandPoint = 0;
					foreach (KeyValuePair<int, byte> tmpRemovedDFGBaseRuinId in tmpRemovedDFGBaseRuinIds)
					{
						SetPreviewReformsCircle(ruinPool[tmpRemovedDFGBaseRuinId.Key].pos, 11.25f, segment, latitudeCount, realRadius, platformSystem, byte.MaxValue);
					}
					if (planet.waterItemId == -2)
					{
						for (int i = 0; i < previewReform.Length; i++)
						{
							if (i >= reformOffsets[num4])
							{
								num4++;
							}
							if (previewReform[i] > 0 && previewReform[i] < 254)
							{
								previewReform[i] = 254;
							}
						}
					}
					else if (saveReform)
					{
						int num12 = latitudeCount / 2;
						for (int j = 0; j < 2; j++)
						{
							int num13 = 0;
							for (int k = 0; k < 4; k++)
							{
								for (float num14 = (float)(j - num12) + 0.5f; num14 < (float)num12; num14 += 2f)
								{
									int num15 = (int)((num14 >= 0f) ? num14 : ((float)num12 - num14));
									int num16 = reformOffsets[num15];
									int num17 = (reformOffsets[num15 + 1] - num16) / 2;
									for (float num18 = (float)((num13 + num15) % 4 - num17) + 0.5f; num18 < (float)num17; num18 += 4f)
									{
										int num19 = (int)((num18 >= 0f) ? num18 : ((float)num17 - num18));
										int num20 = num16 + num19;
										if (previewReform[num20] <= 0 || previewReform[num20] >= 254)
										{
											continue;
										}
										int costSandPoint2 = 0;
										int remSandPoint2 = 0;
										GetLatAndLngRadByReformOffset(num19, num15, out var lngRad, out var latRad);
										if (platformSystem.IsTerrainReformed(platformSystem.GetReformType(num20)))
										{
											previewReform[num20] = 254;
											continue;
										}
										testModLevel.Clear();
										TryComputeFlattenTerrainReform(lngRad, latRad, ref costSandPoint2, ref remSandPoint2, testModLevel, out var hasDepression, num2);
										if (hasDepression)
										{
											estReformCount++;
											costSandPoint += costSandPoint2;
											remSandPoint += remSandPoint2;
											foreach (KeyValuePair<int, int> item2 in testModLevel)
											{
												tmpModLevel[item2.Key] = item2.Value;
											}
										}
										else
										{
											previewReform[num20] = 254;
										}
									}
								}
								num13 += 2;
								if (num13 >= 4)
								{
									num13 = 1;
								}
							}
						}
					}
					else
					{
						for (int l = 0; l < previewReform.Length; l++)
						{
							if (l >= reformOffsets[num4])
							{
								num4++;
							}
							if (previewReform[l] <= 0 || previewReform[l] >= 254)
							{
								continue;
							}
							if (platformSystem.IsTerrainReformed(platformSystem.GetReformType(l)))
							{
								previewReform[l] = 254;
								continue;
							}
							int costSandPoint3 = 0;
							int remSandPoint3 = 0;
							testModLevel.Clear();
							GetLatAndLngRadByReformOffset(l - reformOffsets[num4 - 1], num4 - 1, out var lngRad2, out var latRad2);
							TryComputeFlattenTerrainReformOnOrigin(lngRad2, latRad2, ref costSandPoint3, ref remSandPoint3, testModLevel, out var hasDepression2, num2);
							if (hasDepression2)
							{
								estReformCount++;
								costSandPoint += costSandPoint3;
								remSandPoint += remSandPoint3;
								foreach (KeyValuePair<int, int> item3 in testModLevel)
								{
									tmpModLevel[item3.Key] = item3.Value;
								}
							}
							else
							{
								previewReform[l] = 254;
							}
						}
					}
					foreach (KeyValuePair<int, byte> tmpRemovedDFGBaseRuinId2 in tmpRemovedDFGBaseRuinIds)
					{
						TryRemoveDFGBase(ruinPool[tmpRemovedDFGBaseRuinId2.Key].pos, segment, latitudeCount, realRadius, platformSystem, out var testCostSandPoint, out var testGetSandPoint, out var _, ref tmpModLevel, num2);
						SetPreviewReformsCircle(ruinPool[tmpRemovedDFGBaseRuinId2.Key].pos, 11.25f, segment, latitudeCount, realRadius, platformSystem, tmpRemovedDFGBaseRuinId2.Value);
						costSandPoint += testCostSandPoint;
						remSandPoint += testGetSandPoint;
					}
					if (tmpRemovedDFGBaseRuinIds.Count > 0)
					{
						num = (estReformCount = 0);
						for (int m = 0; m < previewReform.Length; m++)
						{
							if (previewReform[m] > 0 && previewReform[m] < 254)
							{
								estReformCount++;
								if (platformSystem.IsTerrainReformed(m))
								{
									num++;
								}
							}
						}
					}
					SyncReformBuffer();
				}
				else
				{
					for (int n = 0; n < previewReform.Length; n++)
					{
						if (n >= reformOffsets[num4])
						{
							num4++;
						}
						if (previewReform[n] > 0 && previewReform[n] < 254)
						{
							estReformCount++;
							if (platformSystem.IsTerrainReformed(platformSystem.GetReformType(n)))
							{
								num++;
								continue;
							}
							GetLatAndLngRadByReformOffset(n - reformOffsets[num4 - 1], num4 - 1, out var lngRad3, out var latRad3);
							ComputeFlattenTerrainReform(lngRad3, latRad3, ref costSandPoint, ref remSandPoint, num2);
						}
					}
				}
			}
		}
		if (estReformCount > 0)
		{
			result |= EBlueprintPasteResult.HasReform;
		}
		else
		{
			if (reformGridIds == null || reformGridIds.Count == 0 || skipAutoReform)
			{
				return;
			}
			if (testModLevel == null)
			{
				testModLevel = new Dictionary<int, int>();
			}
			else
			{
				testModLevel.Clear();
			}
			int num3 = reformGridIds.Count;
			num2 = ((num3 < 100) ? 1f : ((num3 >= 1000) ? 0.3f : 0.6f));
			PlatformSystem platformSystem2 = factory.platformSystem;
			platformSystem2.EnsureReformData();
			int[] array = reformGridIds.ToArray();
			foreach (int num21 in array)
			{
				int reformIndex2 = factory.platformSystem.GetReformIndex(num21 >> 16, num21 & 0xFFFF);
				if (platformSystem2.IsReformBanned(reformIndex2) || platformSystem2.IsTerrainReformed(platformSystem2.GetReformType(reformIndex2)))
				{
					reformGridIds.Remove(num21);
					continue;
				}
				int costSandPoint4 = 0;
				int remSandPoint4 = 0;
				GetLatAndLngRadByGridId(num21, out var lngRad4, out var latRad4);
				testModLevel.Clear();
				TryComputeFlattenTerrainReform(lngRad4, latRad4, ref costSandPoint4, ref remSandPoint4, testModLevel, out var hasDepression3, num2);
				if (hasDepression3)
				{
					costSandPoint += costSandPoint4;
					remSandPoint += remSandPoint4;
					foreach (KeyValuePair<int, int> item4 in testModLevel)
					{
						tmpModLevel[item4.Key] = item4.Value;
					}
				}
				else
				{
					reformGridIds.Remove(num21);
				}
			}
			estReformCount = reformGridIds.Count;
			if (estReformCount > 0)
			{
				result |= EBlueprintPasteResult.BuildingNeedReform;
			}
		}
		if (estReformCount <= 0)
		{
			return;
		}
		estReformCount -= num;
		tmpModLevel.Clear();
		int itemId = 1131;
		int count = estReformCount;
		tmpPackage.TakeTailItems(ref itemId, ref count, out var inc);
		Array.Copy(base.player.package.grids, tmpPackage.grids, tmpPackage.size);
		if (estReformCount > 0)
		{
			int num22 = inc / estReformCount;
			float num23 = (inc - num22 * estReformCount) / estReformCount;
			if (num22 > 10)
			{
				num22 = 10;
			}
			int num24 = num22 + 1;
			if (num24 > 10)
			{
				num24 = 10;
			}
			double num25 = 1.0 + ((double)(1f - num23) * Cargo.incTableMilli[num22] + (double)num23 * Cargo.incTableMilli[num24]);
			estNeedSandCount = (int)(((double)costSandPoint / num25 - (double)remSandPoint * num25) / 3.0);
		}
		else
		{
			estNeedSandCount = (costSandPoint - remSandPoint) / 3;
		}
	}

	private void ClearReformData()
	{
		if (tmpModLevel != null)
		{
			tmpModLevel.Clear();
		}
		if (reformGridIds != null)
		{
			reformGridIds.Clear();
		}
		if (previewReform != null)
		{
			Array.Clear(previewReform, 0, previewReform.Length);
		}
	}

	public void ExpandArrayCapacity(ref ulong[] _arr)
	{
		int num = ((_arr == null) ? 1024 : _arr.Length);
		int num2 = num * 2;
		ulong[] array = _arr;
		_arr = new ulong[num2];
		if (array != null)
		{
			Array.Copy(array, _arr, (num2 > num) ? num : num2);
		}
	}
}
