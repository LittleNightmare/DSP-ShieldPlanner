using System.IO;
using UnityEngine;

public struct FieldGeneratorComponent : IPoolElement
{
	public int id;

	public int entityId;

	public int pcId;

	public Vector4 holder;

	public long energy;

	public long energyCapacity;

	public long energyRequire0;

	public long energyRequire1;

	public double fieldHolding
	{
		get
		{
			double num = (double)(energy - energyRequire0) / (double)(energyRequire1 - energyRequire0);
			if (!(num < 1.0))
			{
				return 1.0;
			}
			if (!(num < 0.0))
			{
				return num;
			}
			return 0.0;
		}
	}

	public int ID
	{
		get
		{
			return id;
		}
		set
		{
			id = value;
		}
	}

	public void Reset()
	{
		id = 0;
		entityId = 0;
		pcId = 0;
		energy = (energyCapacity = (energyRequire0 = (energyRequire1 = 0L)));
	}

	public void Export(BinaryWriter w)
	{
		w.Write(0);
		w.Write(id);
		w.Write(entityId);
		w.Write(pcId);
		w.Write(holder.x);
		w.Write(holder.y);
		w.Write(holder.z);
		w.Write(holder.w);
		w.Write(energy);
		w.Write(energyCapacity);
		w.Write(energyRequire0);
		w.Write(energyRequire1);
	}

	public void Import(BinaryReader r)
	{
		r.ReadInt32();
		id = r.ReadInt32();
		entityId = r.ReadInt32();
		pcId = r.ReadInt32();
		holder.x = r.ReadSingle();
		holder.y = r.ReadSingle();
		holder.z = r.ReadSingle();
		holder.w = r.ReadSingle();
		energy = r.ReadInt64();
		energyCapacity = r.ReadInt64();
		energyRequire0 = r.ReadInt64();
		energyRequire1 = r.ReadInt64();
	}

	public void SetPCState(PowerConsumerComponent[] pcPool)
	{
		double num = (double)(energyCapacity - energy) / (double)(energyCapacity - energyRequire1);
		if (num <= 0.0)
		{
			num = 0.0;
		}
		else if (num < 0.0005)
		{
			num = 0.0005;
		}
		else if (num > 1.0)
		{
			num = 1.0;
		}
		pcPool[pcId].SetRequiredEnergy(num);
	}

	public void InternalUpdate(PlanetFactory factory, double power, ref PowerConsumerComponent pc, ref AnimData anim)
	{
		long num = (long)((double)pc.requiredEnergy * power);
		double num2 = fieldHolding;
		if (num2 < 1E-05)
		{
			num2 = 0.0;
		}
		if (num2 > 0.0)
		{
			num2 = num2 * 0.7 + 0.3;
		}
		else if (num2 > 0.99999)
		{
			num2 = 1.0;
		}
		double num3 = fieldHolding * 0.9 + 0.1;
		if (num3 > 1.0)
		{
			num3 = 1.0;
		}
		energy += num;
		energy -= (long)((double)pc.idleEnergyPerTick * num3 + 0.5);
		if (energy > energyCapacity)
		{
			energy = energyCapacity;
		}
		if (energy < 0)
		{
			energy = 0L;
		}
		holder.w = (float)num2;
		double energyFill = factory.planetATField.energyFill;
		anim.power = (float)((double)energy / (double)energyCapacity);
		anim.time = (float)num2;
		anim.state = ((energy > 0) ? 1u : 0u);
		anim.working_length = (float)((energyFill > 0.0) ? (energyFill * 0.8 + 0.2) : 0.0);
	}
}
