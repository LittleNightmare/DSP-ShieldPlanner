using UnityEngine;

public class Configs : MonoBehaviour
{
	private static Configs instance;

	public GlobalConfig m_global;

	public FactoryConfig m_factory;

	public GPGPUConfig m_gpgpu;

	public BuiltinConfig m_builtin;

	public ModeConfig m_freeMode;

	public CombatConfig m_combat;

	public static bool loaded => instance != null;

	public static GlobalConfig global
	{
		get
		{
			if (!(instance == null))
			{
				return instance.m_global;
			}
			return null;
		}
	}

	public static FactoryConfig factory
	{
		get
		{
			if (!(instance == null))
			{
				return instance.m_factory;
			}
			return null;
		}
	}

	public static GPGPUConfig GPGPU
	{
		get
		{
			if (!(instance == null))
			{
				return instance.m_gpgpu;
			}
			return null;
		}
	}

	public static BuiltinConfig builtin
	{
		get
		{
			if (!(instance == null))
			{
				return instance.m_builtin;
			}
			return null;
		}
	}

	public static ModeConfig freeMode
	{
		get
		{
			if (!(instance == null))
			{
				return instance.m_freeMode;
			}
			return null;
		}
	}

	public static CombatConfig combat
	{
		get
		{
			if (!(instance == null))
			{
				return instance.m_combat;
			}
			return null;
		}
	}

	private void Awake()
	{
		instance = this;
	}

	private void OnDestroy()
	{
		instance = null;
	}
}
