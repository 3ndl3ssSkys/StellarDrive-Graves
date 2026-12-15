using System;
using System.Collections.Generic;
using Graves.Common;
using Ships.Interface.Model;
using Ships.Parts.Common;
using TMPro;
using UnityEngine;

namespace Graves;

public static class GraveParts
{
	public const ushort HeadstoneId = 9100;

	public const ushort PlotId = 9101;

	public static readonly Vector3 PlotOffset = new Vector3(0f, 0f, 0.92f);

	public const float PlotSpacing = 0.86f;

	private static readonly Color Stone = new Color(0.72f, 0.72f, 0.74f);

	private static readonly Color StoneDark = new Color(0.55f, 0.56f, 0.58f);

	private static readonly Color Soil = new Color(0.47f, 0.36f, 0.27f);

	private static readonly Color Engrave = new Color(0.12f, 0.12f, 0.13f, 1f);

	public static void Register()
	{
		PartDef partDef = new PartDef();
		partDef.Id = 9100;
		partDef.AssetName = "ModGravestone";
		partDef.Label = "Gravestone";
		partDef.Description = "Marks where someone died. Recycle it (or its plot) to take everything buried here.";
		partDef.StateClass = "BeaconState";
		partDef.Snap = SnappingStyle.PreciseOnFloor;
		partDef.Mass = 120f;
		partDef.BoundsCenter = new Vector3(0f, 0.53f, 0f);
		partDef.BoundsSize = new Vector3(0.86f, 1.06f, 0.4f);
		partDef.VisualType = typeof(GraveStoneVisual);
		partDef.BuildVisual = BuildHeadstone;
		partDef.InteractionType = typeof(GraveStoneInteraction);
		partDef.InteractCenter = new Vector3(0f, 0.55f, 0f);
		partDef.InteractSize = new Vector3(0.8f, 1.1f, 0.45f);
		partDef.MenuTab = "Extra";
		partDef.Research = new string[2] { "Spaceship Necessities", "Beacons" };
		partDef.Cost.Add(new KeyValuePair<uint, int>(101u, 3));
		PartKit.Register(partDef);
		partDef = new PartDef();
		partDef.Id = 9101;
		partDef.AssetName = "ModGravePlot";
		partDef.Label = "Grave";
		partDef.Description = "Holds what its owner was carrying. Items can be taken out, never put back.";
		partDef.StateClass = "StorageState";
		partDef.Snap = SnappingStyle.PreciseOnFloor;
		partDef.Mass = 60f;
		partDef.BoundsCenter = new Vector3(0f, 0.1f, 0f);
		partDef.BoundsSize = new Vector3(0.8f, 0.2f, 1.32f);
		partDef.VisualType = typeof(DefaultShipPartVisuals);
		partDef.BuildVisual = BuildPlot;
		partDef.InteractionType = typeof(GravePlotInteraction);
		partDef.InteractCenter = new Vector3(0f, 0.14f, 0f);
		partDef.InteractSize = new Vector3(0.84f, 0.3f, 1.34f);
		partDef.MenuTab = "Extra";
		partDef.Research = new string[2] { "Spaceship Necessities", "Beacons" };
		partDef.Cost.Add(new KeyValuePair<uint, int>(110u, 2));
		partDef.Cost.Add(new KeyValuePair<uint, int>(101u, 1));
		PartKit.Register(partDef);
	}

	private static void BuildHeadstone(Transform visual)
	{
		Material material = Looks.Get("grave", Color.white, 0.95f);
		Material mat = material;
		MeshKit meshKit = new MeshKit();
		meshKit.Pal = Palette.Gray;
		meshKit.BevelBox(new Vector3(0f, 0.07f, 0f), new Vector3(0.86f, 0.14f, 0.4f), 0.03f);
		meshKit.ToObject("Plinth", visual, mat);
		MeshKit meshKit2 = new MeshKit
		{
			Pal = Palette.Light
		};
		meshKit2.M = Matrix4x4.Translate(new Vector3(0f, 0.14f, 0f));
		meshKit2.Extrude(MeshKit.RoundedTopSlab(0.64f, 0.92f, 10f), -0.07f, 0.07f);
		List<Vector2> list = new List<Vector2>();
		for (int i = 0; i < 8; i++)
		{
			float f = MathF.PI / 2f + (float)i * MathF.PI / 4f;
			float num = ((i % 2 == 0) ? 0.075f : 0.024f);
			list.Add(new Vector2(Mathf.Cos(f) * num, 0.79f + Mathf.Sin(f) * num));
		}
		meshKit2.Extrude(list, 0.07f, 0.083f, 11, 13, 13);
		meshKit2.ToObject("Slab", visual, material);
		TextMeshPro textMeshPro = PartKit.Text(visual, "Engraving", new Vector3(0f, 0.54f, 0.0712f), Quaternion.Euler(0f, 180f, 0f), 1f, Engrave);
		textMeshPro.rectTransform.sizeDelta = new Vector2(0.52f, 0.62f);
		textMeshPro.enableAutoSizing = true;
		textMeshPro.fontSizeMin = 0.25f;
		textMeshPro.fontSizeMax = 1.1f;
		textMeshPro.lineSpacing = -12f;
		textMeshPro.alignment = TextAlignmentOptions.Center;
		textMeshPro.overflowMode = TextOverflowModes.Truncate;
		textMeshPro.text = "HERE LIES";
	}

	private static void BuildPlot(Transform visual)
	{
		Material material = Looks.Get("grave", Color.white, 0.95f);
		Material mat = material;
		MeshKit meshKit = new MeshKit();
		meshKit.Pal = Palette.Gray;
		float num = 0.78f;
		float num2 = 1.3f;
		float num3 = 0.12f;
		float num4 = 0.08f;
		meshKit.BevelBox(new Vector3((0f - (num - num4)) * 0.5f, num3 * 0.5f, 0f), new Vector3(num4, num3, num2), 0.02f);
		meshKit.BevelBox(new Vector3((num - num4) * 0.5f, num3 * 0.5f, 0f), new Vector3(num4, num3, num2), 0.02f);
		meshKit.BevelBox(new Vector3(0f, num3 * 0.5f, (0f - (num2 - num4)) * 0.5f), new Vector3(num - 2f * num4, num3, num4), 0.02f);
		meshKit.BevelBox(new Vector3(0f, num3 * 0.5f, (num2 - num4) * 0.5f), new Vector3(num - 2f * num4, num3, num4), 0.02f);
		meshKit.Pal = Palette.Light;
		meshKit.BevelBox(new Vector3(0.14f, 0.19f, 0.28f), new Vector3(0.07f, 0.05f, 0.06f), 0.015f, 11, 13, 13);
		meshKit.BevelBox(new Vector3(-0.12f, 0.2f, -0.05f), new Vector3(0.06f, 0.04f, 0.08f), 0.015f, 11, 13, 13);
		meshKit.BevelBox(new Vector3(0.05f, 0.21f, -0.33f), new Vector3(0.05f, 0.04f, 0.05f), 0.012f, 11, 13, 13);
		meshKit.ToObject("Kerb", visual, material);
		MeshKit obj = new MeshKit
		{
			Pal = Palette.Brown,
			M = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3((num - 2f * num4) / 1.2f, 1f, (num2 - 2f * num4) / 1.2f))
		};
		obj.Lathe(profile: new List<Vector2>
		{
			new Vector2(0.6f, 0.04f),
			new Vector2(0.52f, 0.13f),
			new Vector2(0.36f, 0.19f),
			new Vector2(0.16f, 0.215f),
			new Vector2(0f, 0.22f)
		}, center: Vector3.zero, segments: 14, cell: 8, capBottom: true, capTop: false, phase: MathF.PI / 14f);
		obj.ToObject("Mound", visual, mat);
	}
}
