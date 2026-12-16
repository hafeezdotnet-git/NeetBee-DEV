using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace iTutor.Common.Caching;

/// <summary>Settings from the "Redis" configuration section.</summary>
public sealed class NeetBeeCacheOptions
{
    public const string SectionName = "Redis";

    /// <summary>
    /// StackExchange.Redis connection string, e.g. "localhost:6379" (Docker) or
    /// "name.redis.cache.windows.net:6380,password=...,ssl=True" (Azure Cache for Redis).
    /// Empty means "no Redis": everything is cached in this process's memory only.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>Prefix for every key, so several environments can share one Redis server.</summary>
    public string InstanceName { get; set; } = "neetbee:";

    /// <summary>
    /// How long a value read from Redis is also kept in this process's memory. Keeps hot values (the sidebar,
    /// the question bank) off the network; a change made by another server is seen within this time.
    /// </summary>
    public int LocalCacheSeconds { get; set; } = 30;

    /// <summary>
    /// Longest wait for the first connection. Requests wait for it when the app starts, so it is short; a slower
    /// Redis still connects in the background and is used from then on.
    /// </summary>
    public int ConnectTimeoutMs { get; set; } = 2000;

    /// <summary>After Redis fails, how long to wait before trying it again (memory and SQL are used meanwhile).</summary>
    public int RetryAfterSeconds { get; set; } = 30;
}

/// <summary>
/// Shared cache for NEET BEE: Redis when it is reachable, with a short in-memory copy in front of it.
/// When Redis is not configured or not reachable, values are kept in memory and loaded from the database
/// as before, so the site never stops working because of Redis.
/// </summary>
public interface INeetBeeCache
{
    /// <summary>True while Redis is connected and answering.</summary>
    bool IsRedisAvailable { get; }

    /// <summary>The cached value, or the value <paramref name="factory"/> loads (which is then cached).</summary>
    Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> factory, TimeSpan lifetime, CancellationToken cancellationToken = default);

    /// <summary>Stores a value (replacing any cached one).</summary>
    Task SetAsync<T>(string key, T value, TimeSpan lifetime, CancellationToken cancellationToken = default);

    /// <summary>Removes a value, so the next read loads it again (call after saving the data it holds).</summary>
    Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}

public sealed class NeetBeeCache : INeetBeeCache, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IMemoryCache memory;
    private readonly NeetBeeCacheOptions options;
    private readonly ILogger<NeetBeeCache> logger;
    private readonly SemaphoreSlim connectGate = new(1, 1);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> keyGates = new(StringComparer.Ordinal);

    private ConnectionMultiplexer? redis;
    private DateTime retryAfterUtc = DateTime.MinValue;

    public NeetBeeCache(IMemoryCache memory, IOptions<NeetBeeCacheOptions> options, ILogger<NeetBeeCache> logger)
    {
        this.memory = memory;
        this.options = options.Value;
        this.logger = logger;
        if (string.IsNullOrWhiteSpace(this.options.ConnectionString))
            logger.LogWarning("Redis:ConnectionString is not set. Configuration and questions are cached in memory only.");
    }

    public bool IsRedisAvailable => redis is { IsConnected: true };

    public async Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> factory, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        if (memory.TryGetValue(LocalKey(key), out Entry<T>? hit) && hit is not null)
            return hit.Value;

        // One load per key at a time, so a cold start does not send the same query many times.
        var gate = keyGates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (memory.TryGetValue(LocalKey(key), out hit) && hit is not null)
                return hit.Value;

            var db = await GetDatabaseAsync(cancellationToken);
            if (db is not null)
            {
                try
                {
                    var stored = await db.StringGetAsync(ToRedisKey(key));
                    if (stored.HasValue)
                    {
                        var value = JsonSerializer.Deserialize<T>((string)stored!, Json)!;
                        RememberLocally(key, value, lifetime, fromRedis: true);
                        return value;
                    }
                }
                catch (Exception ex) when (IsRedisFailure(ex))
                {
                    MarkRedisDown(ex, "read", key);
                    if (ex is not JsonException) db = null;   // an unreadable value is simply replaced below
                }
            }

            var loaded = await factory(cancellationToken);
            RememberLocally(key, loaded, lifetime, fromRedis: db is not null);
            if (db is not null) await WriteToRedisAsync(db, key, loaded, lifetime);
            return loaded;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        var db = await GetDatabaseAsync(cancellationToken);
        RememberLocally(key, value, lifetime, fromRedis: db is not null);
        if (db is not null) await WriteToRedisAsync(db, key, value, lifetime);
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        memory.Remove(LocalKey(key));
        var db = await GetDatabaseAsync(cancellationToken);
        if (db is null) return;
        try
        {
            await db.KeyDeleteAsync(ToRedisKey(key));
        }
        catch (Exception ex) when (IsRedisFailure(ex))
        {
            MarkRedisDown(ex, "delete", key);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (redis is not null) await redis.DisposeAsync();
        connectGate.Dispose();
    }

    // ------------------------------------------------------------------ helpers

    private sealed record Entry<T>(T Value);

    private string LocalKey(string key) => "neetbee-cache:" + key;
    private RedisKey ToRedisKey(string key) => options.InstanceName + key;

    /// <summary>
    /// Keeps a copy in memory: briefly when Redis holds the value (so other servers' changes are seen soon),
    /// for the full lifetime when Redis is not available (memory is then the only cache).
    /// </summary>
    private void RememberLocally<T>(string key, T value, TimeSpan lifetime, bool fromRedis)
    {
        var local = fromRedis ? TimeSpan.FromSeconds(Math.Max(1, options.LocalCacheSeconds)) : lifetime;
        if (local > lifetime) local = lifetime;
        memory.Set(LocalKey(key), new Entry<T>(value), local);
    }

    private async Task WriteToRedisAsync<T>(IDatabase db, string key, T value, TimeSpan lifetime)
    {
        try
        {
            await db.StringSetAsync(ToRedisKey(key), JsonSerializer.Serialize(value, Json), lifetime);
        }
        catch (Exception ex) when (IsRedisFailure(ex))
        {
            MarkRedisDown(ex, "write", key);
        }
    }

    /// <summary>The Redis database, or null when Redis is not configured or is down (retried after a pause).</summary>
    private async Task<IDatabase?> GetDatabaseAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.ConnectionString)) return null;
        if (redis is { IsConnected: true }) return redis.GetDatabase();
        if (DateTime.UtcNow < retryAfterUtc) return null;

        await connectGate.WaitAsync(cancellationToken);
        try
        {
            if (redis is { IsConnected: true }) return redis.GetDatabase();
            if (DateTime.UtcNow < retryAfterUtc) return null;

            if (redis is null)
            {
                var config = ConfigurationOptions.Parse(options.ConnectionString);
                config.AbortOnConnectFail = false;   // keep retrying in the background instead of throwing
                config.ConnectTimeout = Math.Clamp(options.ConnectTimeoutMs, 250, 5000);
                config.ConnectRetry = 1;
                config.SyncTimeout = Math.Min(config.SyncTimeout, 5000);
                config.AsyncTimeout = Math.Min(config.AsyncTimeout, 5000);
                redis = await ConnectionMultiplexer.ConnectAsync(config);
                redis.ConnectionFailed += (_, e) => logger.LogWarning("Redis connection lost ({FailureType}). Using memory and SQL until it is back.", e.FailureType);
                redis.ConnectionRestored += (_, _) => logger.LogInformation("Redis connection restored.");
            }

            if (redis.IsConnected)
            {
                logger.LogInformation("Connected to Redis ({Endpoints}).", string.Join(", ", redis.GetEndPoints().Select(e => e.ToString())));
                return redis.GetDatabase();
            }

            retryAfterUtc = DateTime.UtcNow.AddSeconds(Math.Max(5, options.RetryAfterSeconds));
            logger.LogWarning("Redis is not reachable. Using memory and SQL; will try again after {Seconds} s.", options.RetryAfterSeconds);
            return null;
        }
        catch (Exception ex) when (ex is RedisException or ArgumentException or InvalidOperationException)
        {
            retryAfterUtc = DateTime.UtcNow.AddSeconds(Math.Max(5, options.RetryAfterSeconds));
            logger.LogWarning(ex, "Redis could not be used. Using memory and SQL; will try again after {Seconds} s.", options.RetryAfterSeconds);
            return null;
        }
        finally
        {
            connectGate.Release();
        }
    }

    private static bool IsRedisFailure(Exception ex) => ex is RedisException or TimeoutException or JsonException;

    private void MarkRedisDown(Exception ex, string operation, string key)
    {
        if (ex is JsonException)
        {
            // A value written by an older version of the code: ignore it, it is replaced on this load.
            logger.LogWarning(ex, "Cached value {Key} could not be read and is reloaded.", key);
            return;
        }
        retryAfterUtc = DateTime.UtcNow.AddSeconds(Math.Max(5, options.RetryAfterSeconds));
        logger.LogWarning(ex, "Redis {Operation} failed for {Key}. Using memory and SQL for {Seconds} s.", operation, key, options.RetryAfterSeconds);
    }
}
