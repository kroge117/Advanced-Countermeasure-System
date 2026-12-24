using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace AdvancedCountermeasureSystem;

internal static class NativeFields
{
    internal static FieldInfo Field(Type type, string name) => AccessTools.Field(type, name);
    internal static T Get<T>(object obj, string name)
    {
        FieldInfo field = Field(obj.GetType(), name);
        return field == null ? default(T) : (T)field.GetValue(obj);
    }
    internal static bool Set(object obj, string name, object value)
    {
        FieldInfo field = Field(obj.GetType(), name);
        if (field == null) return false;
        field.SetValue(obj, value);
        return true;
    }
    internal static Array GetArray(object obj, string name) => Get<Array>(obj, name);
    internal static void Copy(object source, object destination, string name)
    {
        FieldInfo f = Field(source.GetType(), name);
        if (f != null) Set(destination, name, f.GetValue(source));
    }
    internal static bool StaticBool(string typeName, string member)
    {
        Type type = AccessTools.TypeByName(typeName);
        if (type == null) return false;
        PropertyInfo p = AccessTools.Property(type, member);
        if (p != null) return (bool)p.GetValue(null);
        FieldInfo f = AccessTools.Field(type, member);
        return f != null && (bool)f.GetValue(null);
    }

    internal static bool IsServerOrSinglePlayer()
    {
        // Boscali's GameAccess.IsServer wraps the game network singleton. Keep local steering
        // authoritative: server in multiplayer, or no active network client in single player.
        Type type = AccessTools.TypeByName("NuclearOption.Networking.NetworkManagerNuclearOption");
        if (type == null) return true;
        UnityEngine.Object[] managers = Resources.FindObjectsOfTypeAll(type);
        if (managers == null || managers.Length == 0) return true;
        object manager = managers[0];
        object server = ReadMember(manager, type, "Server");
        object client = ReadMember(manager, type, "Client");
        if (IsActive(server)) return true;
        return !IsActive(client);
    }

    private static object ReadMember(object instance, Type type, string name)
    {
        PropertyInfo property = AccessTools.Property(type, name);
        if (property != null) return property.GetValue(instance);
        FieldInfo field = AccessTools.Field(type, name);
        return field != null ? field.GetValue(instance) : null;
    }

    private static bool IsActive(object networkSide)
    {
        if (networkSide == null) return false;
        object value = ReadMember(networkSide, networkSide.GetType(), "Active");
        return value is bool active && active;
    }
}


