using Campusza.Services.Campusza;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace Campusza.Tests;

public class CampuszaCacheTests
{
    private static CampuszaCache CreateCache()
    {
        var memory = new MemoryCache(new MemoryCacheOptions
        {
            SizeLimit = 1000,
        });
        return new CampuszaCache(memory);
    }

    [Fact]
    public async Task Cache_hit_returns_stored_value_without_calling_factory_again()
    {
        var cache = CreateCache();
        var calls = 0;

        var first = await cache.GetOrCreateAsync("org-a", CampuszaCache.Homework, "class:1", CampuszaCache.HomeworkTtl, () =>
        {
            calls++;
            return Task.FromResult("hw-a");
        });
        var second = await cache.GetOrCreateAsync("org-a", CampuszaCache.Homework, "class:1", CampuszaCache.HomeworkTtl, () =>
        {
            calls++;
            return Task.FromResult("hw-b");
        });

        Assert.Equal("hw-a", first);
        Assert.Equal("hw-a", second);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Cache_keys_are_isolated_by_organization()
    {
        var cache = CreateCache();

        var orgA = await cache.GetOrCreateAsync("org-a", CampuszaCache.Notices, "audience:student", CampuszaCache.NoticesTtl,
            () => Task.FromResult("notice-a"));
        var orgB = await cache.GetOrCreateAsync("org-b", CampuszaCache.Notices, "audience:student", CampuszaCache.NoticesTtl,
            () => Task.FromResult("notice-b"));

        Assert.Equal("notice-a", orgA);
        Assert.Equal("notice-b", orgB);
        Assert.Contains("org-a", cache.DataKey("org-a", CampuszaCache.Notices, "audience:student"));
        Assert.Contains("org-b", cache.DataKey("org-b", CampuszaCache.Notices, "audience:student"));
        Assert.DoesNotContain("org-b", cache.DataKey("org-a", CampuszaCache.Notices, "audience:student"));
    }

    [Fact]
    public async Task Write_invalidation_clears_only_that_organization_slice()
    {
        var cache = CreateCache();
        var orgACalls = 0;
        var orgBCalls = 0;

        await cache.GetOrCreateAsync("org-a", CampuszaCache.Exams, "published:c1", CampuszaCache.ExamsTtl, () =>
        {
            orgACalls++;
            return Task.FromResult("exam-a");
        });
        await cache.GetOrCreateAsync("org-b", CampuszaCache.Exams, "published:c1", CampuszaCache.ExamsTtl, () =>
        {
            orgBCalls++;
            return Task.FromResult("exam-b");
        });

        cache.Invalidate("org-a", CampuszaCache.Exams);

        var orgA = await cache.GetOrCreateAsync("org-a", CampuszaCache.Exams, "published:c1", CampuszaCache.ExamsTtl, () =>
        {
            orgACalls++;
            return Task.FromResult("exam-a-2");
        });
        var orgB = await cache.GetOrCreateAsync("org-b", CampuszaCache.Exams, "published:c1", CampuszaCache.ExamsTtl, () =>
        {
            orgBCalls++;
            return Task.FromResult("exam-b-2");
        });

        Assert.Equal("exam-a-2", orgA);
        Assert.Equal("exam-b", orgB);
        Assert.Equal(2, orgACalls);
        Assert.Equal(1, orgBCalls);
    }

    [Fact]
    public void Auth_user_cache_hit_and_invalidation()
    {
        var cache = CreateCache();
        var caller = new CampuszaCaller
        {
            userId = "user-1",
            email = "a@school.test",
            role = "staff",
            organizationId = "org-a",
        };

        cache.SetAuthUser(caller);
        Assert.True(cache.TryGetAuthUser("user-1", out var hit));
        Assert.Equal("staff", hit?.role);

        cache.InvalidateAuthUser("user-1");
        Assert.False(cache.TryGetAuthUser("user-1", out _));
    }

    [Fact]
    public void Auth_user_invalidation_does_not_clear_another_user()
    {
        var cache = CreateCache();
        cache.SetAuthUser(new CampuszaCaller { userId = "user-1", role = "admin", organizationId = "org-a" });
        cache.SetAuthUser(new CampuszaCaller { userId = "user-2", role = "student", organizationId = "org-a" });

        cache.InvalidateAuthUser("user-1");

        Assert.False(cache.TryGetAuthUser("user-1", out _));
        Assert.True(cache.TryGetAuthUser("user-2", out var other));
        Assert.Equal("student", other?.role);
    }
}
