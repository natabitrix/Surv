using Unity.Netcode;

/// <summary>
/// Глобальные флаги текущей сетевой роли в сессии Unity Netcode.
/// </summary>
public static class NetRole
{
    /// <summary>
    /// Запущена ли сетевая сессия в данный момент.
    /// </summary>
    public static bool IsMultiplayer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

    /// <summary>
    /// Текущий экземпляр является сервером (истинно для Dedicated Server и Host).
    /// </summary>
    public static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

    /// <summary>
    /// Текущий экземпляр является клиентом (истинно для обычного Client и Host).
    /// </summary>
    public static bool IsClient => NetworkManager.Singleton != null && NetworkManager.Singleton.IsClient;

    /// <summary>
    /// Текущий экземпляр является хостом (одновременно сервер и клиент).
    /// </summary>
    public static bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;

    /// <summary>
    /// Текущий экземпляр является только обычным клиентом (исключая хоста и сервер).
    /// </summary>
    public static bool IsPureClient => IsClient && !IsServer;

    /// <summary>
    /// Является ли текущий экземпляр локальным/главным 
    /// (истинно для SinglePlayer, Host и Dedicated Server; ложно для обычного Client).
    /// </summary>
    public static bool IsLocalOrServer => !IsPureClient;

    /// <summary>
    /// Текущий экземпляр является только выделенным сервером (без локального игрока).
    /// </summary>
    public static bool IsDedicatedServer => IsServer && !IsClient;

    /// <summary>
    /// Синглплеер (сеть не инициализирована или не запущена).
    /// </summary>
    public static bool IsSinglePlayer => !IsMultiplayer;
}
