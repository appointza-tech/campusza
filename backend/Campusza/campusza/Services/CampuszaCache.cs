using Microsoft.Extensions.Caching.Memory;

namespace Campusza.Services.Campusza
{
    /// <summary>
    /// Org-scoped in-memory cache. Every school-data key includes organization_id.
    /// Writes bump a per-org slice version so later reads miss without scanning keys.
    /// </summary>
    public sealed class CampuszaCache
    {
        public const string Homework = "homework";
        public const string Exams = "exams";
        public const string Timetable = "timetable";
        public const string Calendar = "calendar";
        public const string Notices = "notices";

        public static readonly TimeSpan HomeworkTtl = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan ExamsTtl = TimeSpan.FromMinutes(15);
        public static readonly TimeSpan TimetableTtl = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan CalendarTtl = TimeSpan.FromMinutes(15);
        public static readonly TimeSpan NoticesTtl = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan AuthUserTtl = TimeSpan.FromSeconds(90);

        private readonly IMemoryCache cache;

        public CampuszaCache(IMemoryCache cache)
        {
            this.cache = cache;
        }

        public async Task<T> GetOrCreateAsync<T>(
            string organizationId,
            string slice,
            string keySuffix,
            TimeSpan ttl,
            Func<Task<T>> factory)
        {
            var orgId = (organizationId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(orgId) || string.IsNullOrWhiteSpace(slice))
                return await factory();

            var key = DataKey(orgId, slice, keySuffix);
            if (cache.TryGetValue(key, out T? cached) && cached is not null)
                return cached;

            var value = await factory();
            if (value is not null)
            {
                cache.Set(key, value, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = ttl,
                    Size = 1,
                });
            }
            return value;
        }

        public void Invalidate(string organizationId, string slice)
        {
            var orgId = (organizationId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(orgId) || string.IsNullOrWhiteSpace(slice))
                return;

            var versionKey = VersionKey(orgId, slice);
            var next = GetVersion(orgId, slice) + 1;
            cache.Set(versionKey, next, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6),
                Size = 1,
            });
        }

        public bool TryGetAuthUser(string userId, out CampuszaCaller? caller)
        {
            caller = null;
            var id = (userId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(id))
                return false;
            return cache.TryGetValue(AuthUserKey(id), out caller) && caller != null;
        }

        public void SetAuthUser(CampuszaCaller caller)
        {
            if (caller == null || string.IsNullOrWhiteSpace(caller.userId))
                return;
            cache.Set(AuthUserKey(caller.userId.Trim()), caller, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = AuthUserTtl,
                Size = 1,
            });
        }

        public void InvalidateAuthUser(string userId)
        {
            var id = (userId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(id))
                return;
            cache.Remove(AuthUserKey(id));
        }

        public string DataKey(string organizationId, string slice, string keySuffix)
        {
            var orgId = (organizationId ?? "").Trim();
            var version = GetVersion(orgId, slice);
            return $"cz:{orgId}:{slice}:v{version}:{keySuffix ?? ""}";
        }

        private long GetVersion(string organizationId, string slice)
        {
            var versionKey = VersionKey(organizationId, slice);
            if (cache.TryGetValue(versionKey, out long version))
                return version;
            cache.Set(versionKey, 0L, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6),
                Size = 1,
            });
            return 0L;
        }

        private static string VersionKey(string organizationId, string slice) =>
            $"cz:ver:{organizationId}:{slice}";

        private static string AuthUserKey(string userId) =>
            $"cz:authuser:{userId}";
    }
}
