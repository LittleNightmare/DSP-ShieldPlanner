using System;
using System.IO;
using UnityEngine;

public class PlanetATField
{
	public struct RayTest
	{
		public ERayTestSkillType skillType;

		public int skillId;

		public int testState;

		public Vector3 beginPos;

		public Vector3 endPos;

		public float dist;

		public Vector3 endNormal;
	}

	public long energy;

	public long energyMax;

	public long energyMaxTarget;

	public int recoverCD;

	public int rigidTime;

	public int generatorCount;

	public Vector4[] generatorMatrix;

	public int generatorCountPresent;

	public Vector4[] generatorMatrixPresent;

	public const int MAX_GENERATOR_COUNT = 80;

	public Vector3[] physicsMeshVertsOriginal;

	public int[] physicsMeshIndicesOriginal;

	public Vector3[] physicsMeshVerts;

	public Vector3[] physicsMeshNorms;

	public uint[] physicsArgs;

	public ComputeBuffer physicsMeshBuffer;

	public ComputeBuffer physicsArgsBuffer;

	public ComputeShader fieldGenerateShader;

	public Mesh physicsMesh;

	public MeshCollider physicsMeshCollider;

	public bool isEmpty;

	public bool isSpherical;

	public Mesh displayMesh;

	public Material displayMaterial;

	public GameData gameData;

	public SpaceSector spaceSector;

	public PlanetData planet;

	public PlanetFactory factory;

	public DefenseSystem defense;

	public VectorLF3 planetUPos;

	public VectorLF3 planetPrevUPos;

	public Quaternion planetURot;

	public Quaternion planetPrevURot;

	private float physicsChangeSensitivity;

	private const float kPhysicsScale = 0.05f;

	private const float kInvPhysicsScale = 20f;

	private static Transform _colliderGroup;

	public int rayTestCursor;

	public RayTest[] rayTests;

	private RaycastHit _rch;

	private RCHCPU _rchcpu;

	private Vector3 _zeroVector = Vector3.zero;

	public long atFieldRechargeCurrent;

	public long[] atFieldResistHistory;

	public const float kFieldAltitude = 60.8f;

	public double energyFill
	{
		get
		{
			double num = (((double)energyMax < 400000000.0) ? 400000000.0 : ((double)energyMax));
			return (double)energy / num;
		}
	}

	public double fillDemandRatio { get; private set; }

	public double globeFillRatio => (double)physicsArgs[0] / ((double)physicsMeshVertsOriginal.Length * 1000.0);

	public double globeDefenceCoveryRatio => (double)physicsArgs[1] / ((double)physicsMeshVertsOriginal.Length * 1000.0);

	public int colliderHotTicks { get; private set; }

	public static int recalculateCounter { get; private set; }

	public static int recalculatePhysCounter { get; private set; }

	public static double recalculateTimeCost { get; private set; }

	public static double recalculateAverageTimeCost => recalculateTimeCost / ((double)recalculatePhysCounter + 1E-06);

	private static Transform colliderGroup
	{
		get
		{
			if (_colliderGroup == null)
			{
				GameObject gameObject = new GameObject("ATF Colliders");
				gameObject.transform.position = Vector3.zero;
				gameObject.transform.rotation = Quaternion.identity;
				_colliderGroup = gameObject.transform;
			}
			return _colliderGroup;
		}
	}

	public bool rayTesting { get; private set; }

	public long atFieldResistCurrent
	{
		get
		{
			if (atFieldResistHistory == null)
			{
				return 0L;
			}
			long num = 0L;
			int num2 = atFieldResistHistory.Length;
			for (int i = 0; i < num2; i++)
			{
				num += atFieldResistHistory[i];
			}
			return num;
		}
	}

	public PlanetATField(PlanetData _planet)
	{
		planet = _planet;
		factory = planet.factory;
		defense = factory.defenseSystem;
		gameData = factory.gameData;
		spaceSector = gameData.spaceSector;
		physicsMeshVertsOriginal = Configs.combat.planetATFieldPhysicsVerts;
		physicsMeshIndicesOriginal = Configs.combat.planetATFieldPhysicsIndices;
		physicsMeshVerts = null;
		physicsMeshNorms = null;
		physicsArgs = null;
		physicsMeshBuffer = null;
		physicsArgsBuffer = null;
		fieldGenerateShader = Configs.combat.planetATFieldGenerateShader;
		physicsMesh = null;
		physicsMeshCollider = null;
		isEmpty = true;
		isSpherical = false;
		displayMesh = Configs.combat.planetATFieldDisplayMesh;
		displayMaterial = UnityEngine.Object.Instantiate(Configs.combat.planetATFieldDisplayMat);
		energy = 0L;
		energyMax = 0L;
		energyMaxTarget = 0L;
		recoverCD = 0;
		rigidTime = 0;
		generatorCount = 0;
		generatorMatrix = null;
		generatorCountPresent = 0;
		generatorMatrixPresent = null;
	}

	public PlanetATField(PlanetData _planet, bool import)
	{
		planet = _planet;
		factory = planet.factory;
		defense = factory.defenseSystem;
		gameData = factory.gameData;
		spaceSector = gameData.spaceSector;
		physicsMeshVertsOriginal = Configs.combat.planetATFieldPhysicsVerts;
		physicsMeshIndicesOriginal = Configs.combat.planetATFieldPhysicsIndices;
		physicsMeshVerts = null;
		physicsMeshNorms = null;
		physicsArgs = null;
		physicsMeshBuffer = null;
		physicsArgsBuffer = null;
		fieldGenerateShader = Configs.combat.planetATFieldGenerateShader;
		physicsMesh = null;
		physicsMeshCollider = null;
		isEmpty = true;
		isSpherical = false;
		displayMesh = Configs.combat.planetATFieldDisplayMesh;
		displayMaterial = UnityEngine.Object.Instantiate(Configs.combat.planetATFieldDisplayMat);
		energy = 0L;
		energyMax = 0L;
		energyMaxTarget = 0L;
		recoverCD = 0;
		rigidTime = 0;
		generatorCount = 0;
		generatorMatrix = null;
		generatorCountPresent = 0;
		generatorMatrixPresent = null;
	}

	public void Free()
	{
		energy = 0L;
		energyMax = 0L;
		energyMaxTarget = 0L;
		recoverCD = 0;
		rigidTime = 0;
		generatorCount = 0;
		generatorMatrix = null;
		generatorCountPresent = 0;
		generatorMatrixPresent = null;
		gameData = null;
		spaceSector = null;
		planet = null;
		factory = null;
		spaceSector = null;
		defense = null;
		planetUPos = VectorLF3.zero;
		planetPrevUPos = VectorLF3.zero;
		planetURot = Quaternion.identity;
		planetPrevURot = Quaternion.identity;
		physicsMeshVertsOriginal = null;
		physicsMeshIndicesOriginal = null;
		physicsMeshVerts = null;
		physicsMeshNorms = null;
		physicsArgs = null;
		isEmpty = false;
		isSpherical = false;
		if (physicsMeshBuffer != null)
		{
			physicsMeshBuffer.Release();
			physicsMeshBuffer = null;
		}
		if (physicsArgsBuffer != null)
		{
			physicsArgsBuffer.Release();
			physicsArgsBuffer = null;
		}
		fieldGenerateShader = null;
		if (physicsMeshCollider != null)
		{
			UnityEngine.Object.Destroy(physicsMeshCollider.gameObject);
			physicsMeshCollider = null;
		}
		if (physicsMesh != null)
		{
			UnityEngine.Object.Destroy(physicsMesh);
			physicsMesh = null;
		}
		displayMesh = null;
		if (displayMaterial != null)
		{
			UnityEngine.Object.Destroy(displayMaterial);
			displayMaterial = null;
		}
	}

	public void GameTick(long tick, bool isActive)
	{
		bool num = defense.fieldGenerators.count > 0;
		if (num)
		{
			DeepProfiler.BeginSample(DPEntry.PlanetATField, -1, planet.id);
		}
		if (isActive)
		{
			if (factory.index % 60 == (int)(tick % 60))
			{
				SetPhysicsChangeSensitivity(85.8f);
			}
		}
		else if (factory.index % 180 == (int)(tick % 180))
		{
			SetPhysicsChangeSensitivity(28.6f);
		}
		UpdatePlanetPose(tick);
		if (num)
		{
			DeepProfiler.BeginSample(DPEntry.PlanetATFieldGenerator, -1, planet.id);
		}
		UpdateGeneratorMatrix();
		CheckChangesForRecalculatePhysics();
		if (num)
		{
			DeepProfiler.EndSample(-1, -2L);
		}
		UpdateColliderHotTicks();
		UpdateEnergy();
		ScrollFieldResistHistory();
		if (num)
		{
			DeepProfiler.EndSample(-1, -2L);
		}
	}

	public void UpdatePhysicsShape(bool updateGeneratorMatrix = false)
	{
		if (updateGeneratorMatrix)
		{
			UpdateGeneratorMatrix();
		}
		SetPhysicsChangeSensitivity(10000f);
		CheckChangesForRecalculatePhysics();
	}

	public void UpdateGeneratorMatrix()
	{
		DataPool<FieldGeneratorComponent> fieldGenerators = defense.fieldGenerators;
		int count = fieldGenerators.count;
		generatorCount = 0;
		if (generatorMatrix != null)
		{
			Array.Clear(generatorMatrix, 0, 80);
		}
		if (count <= 0)
		{
			return;
		}
		if (generatorMatrix == null)
		{
			generatorMatrix = new Vector4[80];
		}
		if (generatorMatrixPresent == null)
		{
			generatorMatrixPresent = new Vector4[80];
		}
		FieldGeneratorComponent[] buffer = fieldGenerators.buffer;
		int cursor = fieldGenerators.cursor;
		Array.Clear(generatorMatrix, 0, 80);
		for (int i = 1; i < cursor; i++)
		{
			if (buffer[i].id == i)
			{
				generatorMatrix[generatorCount] = buffer[i].holder;
				generatorCount++;
				if (generatorCount == 80)
				{
					break;
				}
			}
		}
	}

	public void UpdateFillDemandRatio()
	{
		lock (this)
		{
			if (energyMax == 0L || isEmpty || recoverCD > 0)
			{
				fillDemandRatio = 0.0;
				return;
			}
			fillDemandRatio = 3.001 - energyFill * 3.0;
			fillDemandRatio = ((!(fillDemandRatio < 1.0)) ? 1.0 : ((fillDemandRatio < 0.0) ? 0.0 : fillDemandRatio));
		}
	}

	private void UpdateEnergy()
	{
		if (energyMaxTarget > 0)
		{
			energyMax = (long)((double)energyMax * 0.99 + (double)energyMaxTarget * 0.01 + 0.9999);
		}
		else
		{
			energyMax = 0L;
		}
		if (energy > energyMax)
		{
			energy = energyMax;
		}
		if (recoverCD > 0)
		{
			recoverCD--;
		}
		if (rigidTime > 0)
		{
			rigidTime--;
		}
	}

	private void UpdatePlanetPose(long time)
	{
		planetUPos = planet.uPosition;
		planetURot = planet.runtimeRotation;
		if (energy > 0)
		{
			planet.PredictUPose((double)(time - 1) * (1.0 / 60.0), out planetPrevUPos, out planetPrevURot);
			return;
		}
		planetPrevUPos = planetUPos;
		planetPrevURot = planetURot;
	}

	public void BreakShield()
	{
		energy = 0L;
		if (rigidTime == 0)
		{
			recoverCD = 360;
		}
		ClearFieldResistHistory();
	}

	private void CheckChangesForRecalculatePhysics()
	{
		if (physicsChangeSensitivity > 0f)
		{
			float num = 0f;
			int num2 = ((generatorCountPresent > generatorCount) ? generatorCountPresent : generatorCount);
			if (num2 > 0)
			{
				for (int i = 0; i < num2; i++)
				{
					float num3 = generatorMatrixPresent[i].w;
					float num4 = generatorMatrix[i].w;
					float num5 = num4 - num3;
					if (num5 != 0f)
					{
						if (num4 == 1f)
						{
							num4 += 2f;
						}
						else if (num4 == 0f)
						{
							num4 -= 2f;
						}
						if (num3 == 1f)
						{
							num3 += 2f;
						}
						else if (num3 == 0f)
						{
							num3 -= 2f;
						}
						num5 = num4 - num3;
					}
					float num6 = generatorMatrix[i].x - generatorMatrixPresent[i].x;
					float num7 = generatorMatrix[i].y - generatorMatrixPresent[i].y;
					float num8 = generatorMatrix[i].z - generatorMatrixPresent[i].z;
					num += ((num6 < 0f) ? (0f - num6) : num6);
					num += ((num7 < 0f) ? (0f - num7) : num7);
					num += ((num8 < 0f) ? (0f - num8) : num8);
					num += ((num5 < 0f) ? (0f - num5) : num5);
					if (num * physicsChangeSensitivity > 0.9999f)
					{
						RecalculatePhysicsShape();
						break;
					}
				}
			}
		}
		physicsChangeSensitivity = 0f;
	}

	private void CreatePhysics()
	{
		int num = physicsMeshVertsOriginal.Length;
		if (physicsMeshVerts == null)
		{
			physicsMeshVerts = new Vector3[num];
		}
		if (physicsMeshNorms == null)
		{
			physicsMeshNorms = new Vector3[num];
		}
		if (physicsArgs == null)
		{
			physicsArgs = new uint[10];
		}
		if (physicsMeshBuffer == null)
		{
			physicsMeshBuffer = new ComputeBuffer(num * 2, 12, ComputeBufferType.Default);
		}
		if (physicsArgsBuffer == null)
		{
			physicsArgsBuffer = new ComputeBuffer(10, 4, ComputeBufferType.Default);
		}
		if (physicsMesh == null)
		{
			physicsMesh = new Mesh();
			physicsMesh.vertices = physicsMeshVertsOriginal;
			physicsMesh.normals = physicsMeshNorms;
			physicsMesh.triangles = physicsMeshIndicesOriginal;
			float num2 = (planet.realRadius + 60.8f + 0.2f) * 2f * 0.05f;
			physicsMesh.bounds = new Bounds(new Vector3(0f, 0f, 0f), new Vector3(num2, num2, num2));
		}
	}

	private void ClearPhysics()
	{
		physicsMeshVerts = null;
		physicsMeshNorms = null;
		physicsArgs = null;
		if (physicsMeshBuffer != null)
		{
			physicsMeshBuffer.Release();
			physicsMeshBuffer = null;
		}
		if (physicsArgsBuffer != null)
		{
			physicsArgsBuffer.Release();
			physicsArgsBuffer = null;
		}
		if (physicsMesh != null)
		{
			UnityEngine.Object.Destroy(physicsMesh);
			physicsMesh = null;
		}
		if (physicsMeshCollider != null)
		{
			UnityEngine.Object.Destroy(physicsMeshCollider.gameObject);
			physicsMeshCollider = null;
		}
		isEmpty = true;
		isSpherical = false;
	}

	public void SetPhysicsChangeSensitivity(float sens)
	{
		if (sens > physicsChangeSensitivity)
		{
			physicsChangeSensitivity = sens;
		}
	}

	private void RecalculatePhysicsShape()
	{
		HighStopwatch highStopwatch = new HighStopwatch();
		highStopwatch.Begin();
		if (generatorCount > 0)
		{
			CreatePhysics();
			int num = physicsMeshVertsOriginal.Length;
			Array.Copy(physicsMeshVertsOriginal, physicsMeshVerts, num);
			Array.Clear(physicsArgs, 0, physicsArgs.Length);
			physicsMeshBuffer.SetData(physicsMeshVerts, 0, 0, num);
			physicsArgsBuffer.SetData(physicsArgs, 0, 0, physicsArgs.Length);
			fieldGenerateShader.SetInt("_VertexCount", num);
			fieldGenerateShader.SetBuffer(0, "_VertexBuffer", physicsMeshBuffer);
			fieldGenerateShader.SetBuffer(0, "_ArgsBuffer", physicsArgsBuffer);
			fieldGenerateShader.SetFloat("_PlanetRadius", planet.realRadius);
			fieldGenerateShader.SetFloat("_PhysicsScale", 0.05f);
			fieldGenerateShader.SetFloat("_FieldAltitude", 60.8f);
			fieldGenerateShader.SetFloat("_K", displayMaterial.GetFloat("_K"));
			fieldGenerateShader.SetInt("_GeneratorCount", generatorCount);
			fieldGenerateShader.SetVectorArray("_GeneratorMatrix", generatorMatrix);
			fieldGenerateShader.Dispatch(0, (num - 1) / 256 + 1, 1, 1);
			physicsMeshBuffer.GetData(physicsMeshVerts, 0, 0, num);
			physicsMeshBuffer.GetData(physicsMeshNorms, 0, num, num);
			physicsArgsBuffer.GetData(physicsArgs, 0, 0, physicsArgs.Length);
			if (physicsArgs[0] != 0 && isEmpty)
			{
				rigidTime = 600;
			}
			if (physicsArgs[0] == 0)
			{
				isEmpty = true;
				isSpherical = false;
			}
			else if (physicsArgs[0] >= num * 1000)
			{
				isEmpty = false;
				isSpherical = true;
			}
			else
			{
				isEmpty = false;
				isSpherical = false;
			}
			double num2 = (double)physicsArgs[0] / ((double)num * 1000.0);
			energyMaxTarget = (long)(1200000000000.0 * num2 + 0.5);
			if (isEmpty || isSpherical)
			{
				CloseColliderObject();
			}
			else if (colliderHotTicks > 0)
			{
				OpenColliderObject();
			}
			else
			{
				CloseColliderObject();
			}
			if (physicsMeshCollider != null)
			{
				physicsMeshCollider.sharedMesh = null;
			}
			if (!isEmpty)
			{
				physicsMesh.vertices = physicsMeshVerts;
				physicsMesh.normals = physicsMeshNorms;
			}
			if (physicsMeshCollider != null)
			{
				physicsMeshCollider.sharedMesh = physicsMesh;
			}
			recalculatePhysCounter++;
		}
		else
		{
			ClearPhysics();
			energyMaxTarget = 0L;
		}
		generatorCountPresent = generatorCount;
		if (generatorMatrix != null)
		{
			if (generatorMatrixPresent == null)
			{
				generatorMatrixPresent = new Vector4[80];
			}
			Array.Copy(generatorMatrix, generatorMatrixPresent, 80);
		}
		else
		{
			generatorMatrixPresent = null;
		}
		recalculateCounter++;
		recalculateTimeCost += highStopwatch.duration;
	}

	public void SetColliderHot(int hotTicks = 900)
	{
		colliderHotTicks = ((colliderHotTicks > hotTicks) ? colliderHotTicks : hotTicks);
		if (hotTicks > 0)
		{
			if (isEmpty || isSpherical)
			{
				CloseColliderObject();
			}
			else
			{
				OpenColliderObject();
			}
		}
	}

	private void UpdateColliderHotTicks()
	{
		if (colliderHotTicks > 0)
		{
			colliderHotTicks--;
			if (colliderHotTicks <= 0)
			{
				CloseColliderObject();
			}
		}
	}

	private void OpenColliderObject()
	{
		if (physicsMeshCollider == null)
		{
			GameObject gameObject = new GameObject(planet.displayName);
			gameObject.transform.SetParent(colliderGroup, worldPositionStays: false);
			gameObject.transform.SetIdentity();
			gameObject.layer = 1;
			gameObject.SetActive(value: true);
			physicsMeshCollider = gameObject.AddComponent<MeshCollider>();
			physicsMeshCollider.convex = false;
			physicsMeshCollider.cookingOptions = MeshColliderCookingOptions.None;
			if (physicsMesh != null)
			{
				physicsMeshCollider.sharedMesh = physicsMesh;
			}
		}
	}

	private void CloseColliderObject()
	{
		if (physicsMeshCollider != null)
		{
			if (colliderGroup.childCount <= 1)
			{
				UnityEngine.Object.Destroy(colliderGroup.gameObject);
			}
			else
			{
				UnityEngine.Object.Destroy(physicsMeshCollider.gameObject);
			}
			physicsMeshCollider = null;
		}
	}

	public void BeginRayTests(int hotTicks = 900)
	{
		if (!rayTesting)
		{
			SetColliderHot(hotTicks);
			rayTesting = true;
			rayTestCursor = 1;
			if (rayTests == null)
			{
				rayTests = new RayTest[32];
			}
		}
	}

	public void AddRaycastTest(ERayTestSkillType skillType, int skillId, ref Vector3 beginPos, ref Vector3 endPos, float extendDist)
	{
		if (rayTesting)
		{
			if (rayTestCursor == rayTests.Length)
			{
				RayTest[] array = rayTests;
				rayTests = new RayTest[rayTests.Length * 2];
				Array.Copy(array, rayTests, array.Length);
			}
			ref RayTest reference = ref rayTests[rayTestCursor];
			reference.skillType = skillType;
			reference.skillId = skillId;
			reference.testState = 0;
			reference.beginPos = beginPos;
			reference.endPos = endPos;
			reference.endNormal.x = endPos.x - beginPos.x;
			reference.endNormal.y = endPos.y - beginPos.y;
			reference.endNormal.z = endPos.z - beginPos.z;
			reference.dist = reference.endNormal.magnitude;
			if (reference.dist > 0f)
			{
				reference.endNormal.x /= reference.dist;
				reference.endNormal.y /= reference.dist;
				reference.endNormal.z /= reference.dist;
			}
			reference.dist += extendDist;
			rayTestCursor++;
		}
	}

	public void DoRayTests()
	{
		if (!rayTesting || rayTestCursor <= 1 || isEmpty || energy <= 0)
		{
			return;
		}
		SetColliderHot(1);
		float num = planet.realRadius - 2f;
		num *= num;
		float radius = planet.realRadius + 60.8f;
		for (int i = 1; i < rayTestCursor; i++)
		{
			ref RayTest reference = ref rayTests[i];
			float dist = reference.dist;
			Vector3 dir = reference.endNormal;
			if (isSpherical)
			{
				reference.testState = 0;
				if (Phys.RayCastSphere(ref reference.beginPos, ref dir, dist, ref _zeroVector, radius, out _rchcpu))
				{
					reference.testState = 3;
					reference.dist = _rchcpu.dist;
					reference.endPos = _rchcpu.point;
					reference.endNormal = _rchcpu.normal;
				}
				continue;
			}
			reference.testState = 0;
			if (physicsMeshCollider.Raycast(new Ray(reference.beginPos * 0.05f, dir), out _rch, dist * 0.05f))
			{
				reference.endPos = _rch.point;
				reference.endPos.x *= 20f;
				reference.endPos.y *= 20f;
				reference.endPos.z *= 20f;
				if (reference.endPos.sqrMagnitude >= num)
				{
					reference.testState = 2;
					reference.dist = _rch.distance * 20f;
					reference.endNormal = _rch.normal;
				}
				else
				{
					reference.testState = 1;
					reference.dist = _rch.distance * 20f;
					reference.endNormal = _rch.normal;
				}
			}
		}
	}

	public void EndRayTests()
	{
		int astroId = factory.planet.astroId;
		for (int i = 1; i < rayTestCursor; i++)
		{
			if (rayTests[i].skillId > 0 && rayTests[i].testState > 0)
			{
				factory.skillSystem.PlanetATFieldRaycastHitCallback(astroId, i, ref rayTests[i]);
			}
		}
		rayTesting = false;
	}

	public int TakeDamage(int damage, long energyRate)
	{
		long num = energy / energyRate;
		if (num > damage)
		{
			num = damage;
		}
		energy -= damage * energyRate;
		MarkFieldResist(damage, energyRate);
		if (energy < energyRate)
		{
			BreakShield();
		}
		damage -= (int)num;
		return damage;
	}

	public bool TestRelayCondition(Vector3 relayPos)
	{
		if (rayTesting)
		{
			return false;
		}
		if (isEmpty || energy <= 0)
		{
			return true;
		}
		if (isSpherical)
		{
			return false;
		}
		BeginRayTests(90);
		Vector3 beginPos = relayPos * 1.4f;
		Vector3 endPos = relayPos * 0.5f;
		AddRaycastTest(ERayTestSkillType.None, 0, ref beginPos, ref endPos, 0f);
		DoRayTests();
		EndRayTests();
		return rayTests[1].testState <= 1;
	}

	public void MarkFieldResist(int damage, long rate)
	{
		if (atFieldResistHistory == null)
		{
			atFieldResistHistory = new long[60];
		}
		long num = damage * rate;
		atFieldResistHistory[0] += num;
	}

	private void ScrollFieldResistHistory()
	{
		if (energy != 0L && atFieldResistHistory != null)
		{
			Array.Copy(atFieldResistHistory, 0, atFieldResistHistory, 1, atFieldResistHistory.Length - 1);
			atFieldResistHistory[0] = 0L;
		}
	}

	public void ClearFieldResistHistory()
	{
		atFieldResistHistory = null;
	}

	public void RenderDisplay()
	{
		if (generatorCount > 0 && generatorMatrix != null)
		{
			float realRadius = planet.realRadius;
			float value = ((!((float)energy > 0.001f)) ? 1 : 0);
			displayMaterial.SetFloat("_IsBroken", value);
			displayMaterial.SetFloat("_PlanetRadius", realRadius);
			displayMaterial.SetFloat("_FieldAltitude", 60.8f);
			displayMaterial.SetInt("_GeneratorCount", generatorCount);
			displayMaterial.SetVectorArray("_GeneratorMatrix", generatorMatrix);
			float num = (realRadius + 60.8f + 0.2f) * 2f;
			Graphics.DrawMesh(matrix: new Matrix4x4
			{
				m00 = num,
				m11 = num,
				m22 = num,
				m33 = 1f
			}, mesh: displayMesh, material: displayMaterial, layer: 1);
		}
	}

	public void Export(BinaryWriter w)
	{
		w.Write(0);
		w.Write(energy);
		w.Write(energyMax);
		w.Write(energyMaxTarget);
		w.Write(recoverCD);
		w.Write(rigidTime);
	}

	public void Import(BinaryReader r)
	{
		r.ReadInt32();
		energy = r.ReadInt64();
		energyMax = r.ReadInt64();
		energyMaxTarget = r.ReadInt64();
		recoverCD = r.ReadInt32();
		rigidTime = r.ReadInt32();
	}
}
