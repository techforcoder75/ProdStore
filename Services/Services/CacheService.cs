

using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;

namespace StoreAPI.Services
{
    public interface ICacheService
    {
        Task<T?> GetAsync<T>(string key);
        Task SetAsycn<T>(string key, T value, TimeSpan? expiration = null);
        Task RemoveAsync(string key);
    }
    public class CacheService : ICacheService
    {
        private readonly IDistributedCache _cache;
        public CacheService(IDistributedCache cache)
        {
            _cache = cache;
        }

        public async Task<T?> GetAsync<T>(string key)
        {
            try
            {
                var cachedData = await _cache.GetStringAsync(key);
                if (string.IsNullOrEmpty(cachedData))
                    return default;

                return JsonSerializer.Deserialize<T>(cachedData);
            }
            catch(Exception ex)
            {
                Console.WriteLine("This error should be saved into DB");
                return default;
            }
        }
        public async Task SetAsycn<T>(
            string key,
            T value,
            TimeSpan? expiration = null)
        {
            try
            {
                var options = new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow =
                        expiration ?? TimeSpan.FromMinutes(5)
                };

                var serializedData = JsonSerializer.Serialize(value);
                await _cache.SetStringAsync(key, serializedData, options);
            }
            catch (Exception ex)
            {
                Console.WriteLine("This error should be saved into DB");
            }
        }

        public async Task RemoveAsync(string key)
        {
            try
            {
                await _cache.RemoveAsync(key);
            }
            catch (Exception ex)
            {
                Console.WriteLine("This error should be saved into DB");
            }
        }

    }
}
