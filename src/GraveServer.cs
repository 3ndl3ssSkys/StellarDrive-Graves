using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet.Connection;
using Graves.Common;
using HarmonyLib;
using Items.Interface.Service;
using Items.Model;
using Managers.Interface.Model;
using Managers.Server.Services;
using Players;
using Players.Interface.Model;
using Players.Inventory;
using Players.Network;
using Players.Network.Services;
using Players.Services;
using Ships;
using Ships.Interface.Model.Gases;
using Ships.Interface.Model.Parts;
using Ships.Interface.Model.Parts.State;
using Ships.Interface.Model.Placement;
using Ships.Interface.Services;
using Ships.Network.Service;
using Ships.Services;
using UnityEngine;
using WorldObjects.Interface.Model;
using WorldObjects.Interface.Services;
using WorldTracking.Interface.Model.Spaces;
using WorldTracking.Interface.Model.Spaces.Common;
using WorldTracking.Interface.Services;

namespace Graves;

public static class GraveServer
{
	private class Pending
	{
		public TrackedPlayerServer Player;

		public PlayerStateSnapshot Snap;
	}

	public class Grave
	{
		public TrackedShipServer Ship;

		public StatefulPart Headstone;

		public List<StatefulPart> Plots = new List<StatefulPart>();

		public GraveData Data;
	}

	private static readonly uint[] RespawnGear = new uint[3] { 0u, 1u, 2u };

	public static bool GraveWhenEmpty = false;

	public static float VisitReach = 6f;

	[ThreadStatic]
	private static Pending _pending;

	public static uint LastGraveShip;

	private static FieldInfo _txPlayerState;

	public static int Refused;

	private static FieldInfo _opsField;

	public static void Patch(HarmonyLib.Harmony h)
	{
		MethodInfo methodInfo = typeof(PlayerRespawnService).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault((MethodInfo m) => m.Name.StartsWith("RpcLogic___Respawn_ServerRpc"));
		if (methodInfo == null)
		{
			Log.Error("PlayerRespawnService has no Respawn RPC in this build - graves will NOT be created.");
		}
		else
		{
			h.Patch(methodInfo, new HarmonyMethod(typeof(GraveServer), "RespawnPrefix"), new HarmonyMethod(typeof(GraveServer), "RespawnPostfix"));
		}
		Type typeFromHandle = typeof(PlayerInventoryTransactions);
		h.Patch(typeFromHandle.GetMethod("MoveItem"), new HarmonyMethod(typeof(GraveServer), "MoveItemPrefix"));
		h.Patch(typeFromHandle.GetMethod("MoveSplitItem"), new HarmonyMethod(typeof(GraveServer), "MoveSplitPrefix"));
		h.Patch(typeFromHandle.GetMethod("ShiftItem"), new HarmonyMethod(typeof(GraveServer), "ShiftPrefix"));
		h.Patch(typeFromHandle.GetMethod("ShiftSplitItem"), new HarmonyMethod(typeof(GraveServer), "ShiftPrefix"));
		MethodInfo methodInfo2 = typeof(ShipInteractionService).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault((MethodInfo m) => m.Name.StartsWith("RpcLogic___RemoveFloatingPart_ServerRPC"));
		if (methodInfo2 == null)
		{
			Log.Error("no RemoveFloatingPart RPC - recycling a grave will use the game's default (items to the recycler, grave parts one by one).");
		}
		else
		{
			h.Patch(methodInfo2, new HarmonyMethod(typeof(GraveServer), "RemoveFloatingPrefix"));
		}
		MethodInfo methodInfo3 = typeof(ShipInteractionService).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault((MethodInfo m) => m.Name.StartsWith("RpcLogic___StartInteract_ServerRPC"));
		if (methodInfo3 != null)
		{
			h.Patch(methodInfo3, new HarmonyMethod(typeof(GraveServer), "StartInteractPrefix"));
		}
	}

	private static void RespawnPrefix(object __instance, NetworkConnection __0)
	{
		_pending = null;
		try
		{
			if (!(__0 == null))
			{
				PlayersServerTracker playersServerTracker = Svc.Get<PlayersServerTracker>();
				TrackedPlayerServer trackedPlayerServer = ((playersServerTracker != null) ? playersServerTracker.GetTrackedPlayerFromConnectionId(__0.ClientId) : null);
				if (trackedPlayerServer != null)
				{
					_pending = new Pending
					{
						Player = trackedPlayerServer,
						Snap = trackedPlayerServer.GetStateSnapshot()
					};
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("grave: could not read the dying player: " + ex);
		}
	}

	private static void RespawnPostfix()
	{
		Pending pending = _pending;
		_pending = null;
		if (pending == null)
		{
			return;
		}
		try
		{
			Bury(pending.Snap);
		}
		catch (Exception ex)
		{
			Log.Error("grave: could not bury " + pending.Snap.Name + ": " + ex);
		}
	}

	public static List<InventorySlot> Belongings(PlayerStateSnapshot s)
	{
		IItemSettingsProvider itemSettingsProvider = Svc.Get<IItemSettingsProvider>();
		Dictionary<uint, int> dictionary = new Dictionary<uint, int>();
		List<uint> list = new List<uint>();
		InventorySlot[][] array = new InventorySlot[2][] { s.Toolbar, s.Inventory };
		foreach (InventorySlot[] array2 in array)
		{
			if (array2 == null)
			{
				continue;
			}
			InventorySlot[] array3 = array2;
			for (int j = 0; j < array3.Length; j++)
			{
				InventorySlot inventorySlot = array3[j];
				if (inventorySlot.HasItem && inventorySlot.Quantity != 0)
				{
					if (!dictionary.ContainsKey(inventorySlot.ItemId))
					{
						dictionary[inventorySlot.ItemId] = 0;
						list.Add(inventorySlot.ItemId);
					}
					dictionary[inventorySlot.ItemId] += inventorySlot.Quantity;
				}
			}
		}
		uint[] respawnGear = RespawnGear;
		foreach (uint key in respawnGear)
		{
			if (dictionary.ContainsKey(key))
			{
				dictionary[key]--;
			}
		}
		List<InventorySlot> list2 = new List<InventorySlot>();
		foreach (uint item in list)
		{
			int num = dictionary[item];
			int a = 20;
			try
			{
				ItemSettings itemSettings = itemSettingsProvider?.GetItemSettingsById(item);
				if (itemSettings != null)
				{
					a = Mathf.Max(1, itemSettings.maxStackSize);
				}
			}
			catch
			{
			}
			while (num > 0)
			{
				int num2 = Mathf.Min(num, Mathf.Min(a, 255));
				list2.Add(new InventorySlot
				{
					HasItem = true,
					ItemId = item,
					Quantity = (byte)num2
				});
				num -= num2;
			}
		}
		return list2;
	}

	public static void Bury(PlayerStateSnapshot s)
	{
		List<InventorySlot> list = Belongings(s);
		if (list.Count == 0 && !GraveWhenEmpty)
		{
			Log.Msg(s.Name + " respawned carrying nothing worth burying - no grave.");
			return;
		}
		GraveData data = new GraveData
		{
			Listed = true,
			DiedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
			Owner = GraveData.Clean(s.Name, 40),
			Note = ""
		};
		int plots = Mathf.Max(1, Mathf.CeilToInt((float)list.Count / 10f));
		ISpace obj = Svc.Get<ISpacesServerProvider>()?.GetSpace(s.SpaceId);
		Vector3 vector = s.Rotation * Vector3.up;
		Vector3 vector2 = s.Position - vector * 0.55f;
		Vector3 vector3 = Vector3.ProjectOnPlane(s.Rotation * Vector3.forward, vector);
		if (vector3.sqrMagnitude < 0.0001f)
		{
			vector3 = Vector3.ProjectOnPlane(s.Rotation * Vector3.up, vector);
		}
		Quaternion rot = Quaternion.LookRotation(-vector3.normalized, vector);
		ShipRelativeSpace shipRelativeSpace = obj as ShipRelativeSpace;
		if (shipRelativeSpace != null)
		{
			ShipsServerTracker shipsServerTracker = Svc.Get<ShipsServerTracker>();
			TrackedShipServer trackedShipServer = ((shipsServerTracker != null) ? shipsServerTracker.GetShip(shipRelativeSpace.ShipId) : null);
			if (trackedShipServer != null)
			{
				BuryInShip(trackedShipServer, vector2, rot, data, list, plots);
				return;
			}
		}
		BuryAsNewShip(s.SpaceId, vector2 + vector * 0.02f, rot, s.Velocity, data, list, plots);
	}

	private static List<Vector3> PlotPositions(int plots)
	{
		List<Vector3> list = new List<Vector3>();
		if (plots <= 1)
		{
			list.Add(GraveParts.PlotOffset);
			return list;
		}
		for (int i = 0; i < plots; i++)
		{
			list.Add(GraveParts.PlotOffset + new Vector3(((float)i - (float)(plots - 1) * 0.5f) * 0.86f, 0f, 0f));
		}
		return list;
	}

	private static StorageState PlotState(List<InventorySlot> stuff, int plotIndex)
	{
		InventorySlot[] array = new InventorySlot[10];
		for (int i = 0; i < 10; i++)
		{
			int num = plotIndex * 10 + i;
			if (num < stuff.Count)
			{
				array[i] = stuff[num];
			}
		}
		return Rec.New<StorageState>(new object[4] { "IsInUse", false, "InventorySlots", array });
	}

	private static void BuryAsNewShip(uint spaceId, Vector3 pos, Quaternion rot, Vector3 velocity, GraveData data, List<InventorySlot> stuff, int plots)
	{
		IWorldObjectsIdsServerProvider worldObjectsIdsServerProvider = Svc.Get<IWorldObjectsIdsServerProvider>();
		ISpacesServerProvider spacesServerProvider = Svc.Get<ISpacesServerProvider>();
		ShipsServerTracker shipsServerTracker = Svc.Get<ShipsServerTracker>();
		ShipInteractionNotifier shipInteractionNotifier = Svc.Get<ShipInteractionNotifier>();
		PartSettingsProvider partSettingsProvider = new PartSettingsProvider();
		List<StatefulPart> list = new List<StatefulPart>();
		StatefulPart statefulPart = new StatefulPart(1, partSettingsProvider.GetPartSettingById(9100), new FloatingPartPlacement(Vector3.zero, PartOrientation.Forward));
		statefulPart.State = Rec.New<BeaconState>(new object[4]
		{
			"IsInUse",
			false,
			"Name",
			data.Encode()
		});
		list.Add(statefulPart);
		List<Vector3> list2 = PlotPositions(plots);
		for (int i = 0; i < plots; i++)
		{
			StatefulPart statefulPart2 = new StatefulPart((ushort)(2 + i), partSettingsProvider.GetPartSettingById(9101), new FloatingPartPlacement(list2[i], PartOrientation.Forward));
			statefulPart2.State = PlotState(stuff, i);
			list.Add(statefulPart2);
		}
		uint num = worldObjectsIdsServerProvider.CreateUniqueIdForObject();
		ShipStateSnapshot shipToLoad = new ShipStateSnapshot
		{
			Id = num,
			RelativeSpaceId = spacesServerProvider.GetOrCreateShipRelativeSpace(num),
			SpaceId = spaceId,
			Position = pos,
			Rotation = rot,
			Velocity = velocity,
			RoomGasState = Array.Empty<RoomGasState>(),
			HullParts = Array.Empty<HullPart>(),
			StatefulParts = list.ToArray()
		};
		shipsServerTracker.LoadShip(shipToLoad);
		shipInteractionNotifier?.NotifyShipCreation(spaceId, pos);
		LastGraveShip = num;
		Log.Msg("buried " + data.Owner + ": " + stuff.Count + " stack(s) in " + plots + " plot(s), grave ship " + num + " in space " + spaceId);
	}

	private static void BuryInShip(TrackedShipServer ship, Vector3 feet, Quaternion rot, GraveData data, List<InventorySlot> stuff, int plots)
	{
		PartSettingsProvider partSettingsProvider = new PartSettingsProvider();
		PartOrientation partOrientation = Nearest(rot * Vector3.forward, new PartOrientation[8]
		{
			PartOrientation.Forward,
			PartOrientation.Back,
			PartOrientation.Left,
			PartOrientation.Right,
			PartOrientation.ForwardLeft,
			PartOrientation.ForwardRight,
			PartOrientation.BackLeft,
			PartOrientation.BackRight
		});
		Quaternion quaternion = Quaternion.LookRotation(partOrientation.GetVector3(), Vector3.up);
		ushort partId = ship.AddStatefulPart(partSettingsProvider.GetPartSettingById(9100), new FloatingPartPlacement(feet, partOrientation));
		ship.UpdatePartState(partId, Rec.New<BeaconState>(new object[4]
		{
			"IsInUse",
			false,
			"Name",
			data.Encode()
		}));
		List<Vector3> list = PlotPositions(plots);
		for (int i = 0; i < plots; i++)
		{
			ushort partId2 = ship.AddStatefulPart(partSettingsProvider.GetPartSettingById(9101), new FloatingPartPlacement(feet + quaternion * list[i], partOrientation));
			ship.UpdatePartState(partId2, PlotState(stuff, i));
		}
		LastGraveShip = ship.Id;
		Log.Msg("buried " + data.Owner + " inside ship " + ship.Id + ": " + stuff.Count + " stack(s) in " + plots + " plot(s)");
	}

	private static PartOrientation Nearest(Vector3 v, PartOrientation[] options)
	{
		PartOrientation result = options[0];
		float num = float.MinValue;
		foreach (PartOrientation partOrientation in options)
		{
			float num2 = Vector3.Dot(v.normalized, partOrientation.GetVector3().normalized);
			if (num2 > num)
			{
				num = num2;
				result = partOrientation;
			}
		}
		return result;
	}

	public static Grave Find(TrackedShipServer ship, ushort anyGravePartId)
	{
		if (ship == null)
		{
			return null;
		}
		if (!ship.TryGetStatefulPart(anyGravePartId, out var part))
		{
			return null;
		}
		List<StatefulPart> source = ship.StatefulParts.Where((StatefulPart p) => p.Settings.id == 9100).ToList();
		List<StatefulPart> list = ship.StatefulParts.Where((StatefulPart p) => p.Settings.id == 9101).ToList();
		StatefulPart statefulPart = ((part.Settings.id == 9100) ? part : null);
		if (statefulPart == null && part.Settings.id == 9101)
		{
			statefulPart = source.OrderBy((StatefulPart h) => PlotDistance(h, part)).FirstOrDefault((StatefulPart h) => PlotDistance(h, part) < 0.35f);
		}
		if (statefulPart == null)
		{
			if (part.Settings.id != 9101)
			{
				return null;
			}
			return new Grave
			{
				Ship = ship,
				Data = new GraveData
				{
					Owner = "someone"
				},
				Plots = { part }
			};
		}
		Grave grave = new Grave
		{
			Ship = ship,
			Headstone = statefulPart
		};
		GraveData.TryDecode((statefulPart.State as BeaconState)?.Name, out grave.Data);
		if (grave.Data == null)
		{
			grave.Data = new GraveData();
		}
		foreach (StatefulPart item in list)
		{
			if (PlotDistance(statefulPart, item) < 0.35f)
			{
				grave.Plots.Add(item);
			}
		}
		return grave;
	}

	private static float PlotDistance(StatefulPart head, StatefulPart plot)
	{
		float num = float.MaxValue;
		for (int i = 1; i <= 3; i++)
		{
			foreach (Vector3 item in PlotPositions(i))
			{
				Vector3 vector = head.LocalPosition + head.LocalRotation * item;
				num = Mathf.Min(num, (plot.LocalPosition - vector).magnitude);
			}
		}
		return num;
	}

	public static bool IsGravePart(StatefulPart p)
	{
		if (p != null && p.Settings != null)
		{
			if (p.Settings.id != 9100)
			{
				return p.Settings.id == 9101;
			}
			return true;
		}
		return false;
	}

	private static bool GraveOpen(PlayerInventoryTransactions tx)
	{
		if (_txPlayerState == null)
		{
			_txPlayerState = typeof(PlayerInventoryTransactions).GetField("_playerState", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		}
		PlayerNetworkState playerNetworkState = _txPlayerState?.GetValue(tx) as PlayerNetworkState;
		if (playerNetworkState == null || playerNetworkState.ServerState.Type != PlayerStateType.InteractingWithChest)
		{
			return false;
		}
		IShipsServerProvider shipsServerProvider = Svc.Get<IShipsServerProvider>();
		if (shipsServerProvider == null || !shipsServerProvider.TryGetStatefulPart(new PartContext
		{
			ShipId = playerNetworkState.ServerState.EntityId,
			PartId = playerNetworkState.ServerState.PartId
		}, out var part))
		{
			return false;
		}
		if (part.Settings != null)
		{
			return part.Settings.id == 9101;
		}
		return false;
	}

	private static bool MoveItemPrefix(PlayerInventoryTransactions __instance, ItemSlotId sourceId, ItemSlotId destId)
	{
		if (!GraveOpen(__instance))
		{
			return true;
		}
		if (destId.Type == InventoryType.Chest && sourceId.Type != InventoryType.Chest)
		{
			Refused++;
			return false;
		}
		if (sourceId.Type == InventoryType.Chest && destId.Type != InventoryType.Chest)
		{
			ItemDrop itemAtSlot = __instance.GetItemAtSlot(destId);
			ItemDrop itemAtSlot2 = __instance.GetItemAtSlot(sourceId);
			if (itemAtSlot.Quantity > 0 && itemAtSlot.ItemId != itemAtSlot2.ItemId)
			{
				Refused++;
				return false;
			}
		}
		return true;
	}

	private static bool MoveSplitPrefix(PlayerInventoryTransactions __instance, ItemSlotId sourceId, ItemSlotId destId)
	{
		if (!GraveOpen(__instance))
		{
			return true;
		}
		if (destId.Type == InventoryType.Chest && sourceId.Type != InventoryType.Chest)
		{
			Refused++;
			return false;
		}
		return true;
	}

	private static bool ShiftPrefix(PlayerInventoryTransactions __instance, ItemSlotId request)
	{
		if (!GraveOpen(__instance))
		{
			return true;
		}
		if (request.Type != InventoryType.Chest)
		{
			Refused++;
			return false;
		}
		return true;
	}

	private static bool StartInteractPrefix(PartInteractNetworkRequest __0)
	{
		try
		{
			PartInteractNetworkRequest partInteractNetworkRequest = __0;
			IShipsServerProvider shipsServerProvider = Svc.Get<IShipsServerProvider>();
			if (shipsServerProvider != null && shipsServerProvider.TryGetStatefulPart(new PartContext
			{
				ShipId = partInteractNetworkRequest.ShipId,
				PartId = partInteractNetworkRequest.PartId
			}, out var part) && part.Settings.id == 9100)
			{
				return false;
			}
		}
		catch
		{
		}
		return true;
	}

	private static bool RemoveFloatingPrefix(object __instance, RemoveFloatingPartNetworkRequest __0, NetworkConnection __1)
	{
		try
		{
			if (__1 == null)
			{
				return true;
			}
			uint shipId = __0.ShipId;
			ushort partId = __0.PartId;
			TrackedShipServer trackedShipServer = Svc.Get<ShipsServerTracker>()?.GetShip(shipId);
			if (trackedShipServer == null || !trackedShipServer.TryGetStatefulPart(partId, out var part) || !IsGravePart(part))
			{
				return true;
			}
			TrackedPlayerServer trackedPlayerServer = Svc.Get<PlayersServerTracker>()?.GetTrackedPlayerFromConnectionId(__1.ClientId);
			if (trackedPlayerServer == null)
			{
				return false;
			}
			Dissolve(Find(trackedShipServer, partId), trackedPlayerServer, __instance);
			return false;
		}
		catch (Exception ex)
		{
			Log.Error("grave recycle: " + ex);
			return true;
		}
	}

	public static string Dissolve(Grave g, TrackedPlayerServer player, object interactionService)
	{
		if (g == null)
		{
			return "not a grave";
		}
		foreach (StatefulPart plot in g.Plots)
		{
			if (plot.State is StorageState { IsInUse: not false })
			{
				return "someone has this grave open";
			}
		}
		int num = 0;
		int num2 = 0;
		foreach (StatefulPart plot2 in g.Plots)
		{
			StorageState storageState2 = plot2.State as StorageState;
			if (storageState2 == null)
			{
				continue;
			}
			for (byte b = 0; b < storageState2.SlotCount; b++)
			{
				InventorySlot slot = storageState2.GetSlot(b);
				if (slot.HasItem && slot.Quantity != 0)
				{
					int num3 = Give(player, slot.ItemId, slot.Quantity);
					num += slot.Quantity - num3;
					if (num3 > 0)
					{
						DropAt(g.Ship, plot2.LocalPosition + Vector3.up * 0.4f, slot.ItemId, (byte)num3);
						num2 += num3;
					}
				}
			}
		}
		if (g.Headstone != null)
		{
			ClearTargeting(g.Ship.Id, g.Headstone.Id, interactionService);
		}
		foreach (StatefulPart plot3 in g.Plots)
		{
			g.Ship.RemoveStatefulPart(plot3.Id);
		}
		if (g.Headstone != null)
		{
			g.Ship.RemoveStatefulPart(g.Headstone.Id);
		}
		Log.Msg(player.Name + " dissolved " + ((g.Data != null) ? g.Data.DisplayName : "a grave") + ": " + num + " item(s) taken" + ((num2 > 0) ? (", " + num2 + " dropped (inventory full)") : ""));
		return "ok";
	}

	public static int Give(TrackedPlayerServer player, uint itemId, int quantity)
	{
		if (_opsField == null)
		{
			_opsField = typeof(TrackedPlayerServer).GetField("_inventoryOperations", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		}
		PlayerNetworkInventoryOperations obj = _opsField.GetValue(player) as PlayerNetworkInventoryOperations;
		ItemDrop itemDrop = new ItemDrop
		{
			ItemId = itemId,
			Quantity = (byte)Mathf.Min(quantity, 255)
		};
		byte b = obj.ServerAddItem(itemDrop);
		if (b > 0)
		{
			try
			{
				(Refl.Get(player, "_notifications") as PlayerNetworkInventoryNotifications)?.NotifyItemReceive(new ItemDrop
				{
					ItemId = itemId,
					Quantity = b
				});
			}
			catch
			{
			}
		}
		return quantity - b;
	}

	private static void DropAt(TrackedShipServer ship, Vector3 localPos, uint itemId, byte qty)
	{
		IWorldObjectsServerTracker worldObjectsServerTracker = Svc.Get<IWorldObjectsServerTracker>();
		IWorldTransposeServer worldTransposeServer = Svc.Get<IWorldTransposeServer>();
		if (worldObjectsServerTracker != null && worldTransposeServer != null)
		{
			ISpacesServerProvider spacesServerProvider = Svc.Get<ISpacesServerProvider>();
			uint spaceId = ship.SpaceId;
			Vector3 position = worldTransposeServer.Position(ship.RelativeSpaceId, spaceId, localPos);
			ShipsServerTracker shipsServerTracker = Svc.Get<ShipsServerTracker>();
			ShipRelativeSpace shipRelativeSpace = spacesServerProvider.GetSpace(spaceId) as ShipRelativeSpace;
			TrackedShipServer trackedShipServer = ((shipRelativeSpace != null) ? shipsServerTracker.GetShip(shipRelativeSpace.ShipId) : null);
			if (trackedShipServer != null)
			{
				position = worldTransposeServer.Position(spaceId, trackedShipServer.SpaceId, position);
				spaceId = trackedShipServer.SpaceId;
			}
			worldObjectsServerTracker.CreateObject(new WorldObjectCreationProperties
			{
				Type = WorldObjectType.Item,
				ItemId = itemId,
				PhysicsState = new WorldObjectPhysicsState
				{
					SpaceId = spaceId,
					Position = position,
					Rotation = ship.Rotation,
					Velocity = Vector3.zero
				},
				Content = new ItemDrop
				{
					ItemId = itemId,
					Quantity = qty
				}
			});
		}
	}

	private static void ClearTargeting(uint shipId, ushort partId, object interactionService)
	{
		try
		{
			if (interactionService == null)
			{
				interactionService = UnityEngine.Object.FindFirstObjectByType<ShipInteractionService>();
			}
			typeof(ShipInteractionService).GetMethod("ClearBeaconTargeting", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(interactionService, new object[1]
			{
				new PartContext
				{
					ShipId = shipId,
					PartId = partId
				}
			});
		}
		catch (Exception ex)
		{
			Log.Once("clear-target", "could not clear targeting: " + ex.Message);
		}
	}

	public static string Handle(TrackedPlayerServer player, GraveMsg m)
	{
		Grave grave = Find(Svc.Get<ShipsServerTracker>()?.GetShip(m.Ship), m.Part);
		if (grave == null)
		{
			return "That grave is gone.";
		}
		if (!InReach(player, grave))
		{
			return "You need to be at the grave.";
		}
		switch (m.Kind)
		{
		case 1:
			return TakeAll(grave, player);
		case 2:
			if (grave.Headstone == null)
			{
				return "This grave has no headstone.";
			}
			grave.Data.Note = GraveData.Clean(m.Text, 140);
			Save(grave);
			if (grave.Data.Note.Length <= 0)
			{
				return "Note cleared.";
			}
			return "Note set.";
		case 3:
			if (grave.Headstone == null)
			{
				return "This grave has no headstone.";
			}
			grave.Data.Listed = m.Flag;
			Save(grave);
			if (!m.Flag)
			{
				ClearTargeting(grave.Ship.Id, grave.Headstone.Id, null);
			}
			if (!m.Flag)
			{
				return "Removed from targeting computers.";
			}
			return "Shown on targeting computers again.";
		default:
			return "Unknown request.";
		}
	}

	private static void Save(Grave g)
	{
		BeaconState rec = g.Headstone.State as BeaconState;
		g.Ship.UpdatePartState(g.Headstone.Id, Rec.With(rec, "Name", g.Data.Encode(), "IsInUse", false));
	}

	public static string TakeAll(Grave g, TrackedPlayerServer player)
	{
		int num = 0;
		int num2 = 0;
		foreach (StatefulPart plot in g.Plots)
		{
			StorageState storageState = plot.State as StorageState;
			if (storageState == null)
			{
				continue;
			}
			for (byte b = 0; b < storageState.SlotCount; b++)
			{
				InventorySlot slot = storageState.GetSlot(b);
				if (slot.HasItem && slot.Quantity != 0)
				{
					int num3 = Give(player, slot.ItemId, slot.Quantity);
					num += slot.Quantity - num3;
					num2 += num3;
					InventorySlot slotData = ((num3 > 0) ? new InventorySlot
					{
						HasItem = true,
						ItemId = slot.ItemId,
						Quantity = (byte)num3
					} : default(InventorySlot));
					g.Ship.SetChestSlot(plot.Id, b, slotData);
				}
			}
		}
		if (num == 0 && num2 == 0)
		{
			return "The grave is empty.";
		}
		if (num2 <= 0)
		{
			return "Took everything (" + num + " item(s)).";
		}
		return "Took " + num + " item(s); " + num2 + " did not fit and are still in the grave.";
	}

	private static bool InReach(TrackedPlayerServer player, Grave g)
	{
		try
		{
			IWorldTransposeServer worldTransposeServer = Svc.Get<IWorldTransposeServer>();
			StatefulPart statefulPart = g.Headstone ?? g.Plots.FirstOrDefault();
			if (statefulPart == null)
			{
				return false;
			}
			return (worldTransposeServer.Position(g.Ship.RelativeSpaceId, player.SpaceId, statefulPart.LocalPosition) - player.Position).magnitude <= VisitReach;
		}
		catch
		{
			return true;
		}
	}
}
