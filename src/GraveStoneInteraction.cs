using System.Collections.Generic;
using Graves.Common;
using Players.Interface.Model;

namespace Graves;

public class GraveStoneInteraction : ModPartInteraction
{
	private static readonly List<PartInteractionConfig> _cfg = new List<PartInteractionConfig> { PartKit.Interact("Visit grave") };

	public override IReadOnlyCollection<PartInteractionConfig> Interactions => _cfg;

	public override float DetectionDistance => 3f;

	public override bool Interact(InteractionType type)
	{
		if (type != InteractionType.Interact)
		{
			return false;
		}
		GravesMod.OpenMenu(base.Context);
		return true;
	}
}
