using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Repositories;
using Repositories.Models;
using StoreAPI.Services;

namespace StoreAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ProductController(
        IProductRepository productRepository,
        ICacheService cacheService) : ControllerBase
    {

        [HttpGet("GetProducts")]
        public async Task<IActionResult> GetProducts()
        {
            var cacheKey = "product:all";
            var cachedData =
                await cacheService.GetAsync<List<Product>>(cacheKey);
            if(cachedData != null)
            {
                return Ok(cachedData);
            }

            var products = await productRepository.GetAsync();
            await cacheService.SetAsycn<List<Product>>(cacheKey,
               products,
               TimeSpan.FromMinutes(5));
            return Ok(products);
        }

        [HttpGet("GetById/{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var cacheKey = $"product:{id}";
            var cachedData =
                await cacheService.GetAsync<Product>(cacheKey);
            if (cachedData != null)
            {
                return Ok(cachedData);
            }
            var product = await productRepository.GetByIdAsync(id);
            if (product == null)
                return NotFound($"Product not found for Id: {id}");

            await cacheService.SetAsycn<Product>(cacheKey,
               product);
            return Ok(product);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("AddProduct")]
        public async Task<IActionResult> AddProduct([FromBody] Product product)
        {
            var result = await productRepository.AddAsync(product);
            await cacheService.RemoveAsync("product:all");
            return Ok(result);
        }

        [Authorize(Roles = "Admin, Manager")]
        [HttpPut("UpdateProduct")]
        public async Task<IActionResult> UpdateProduct([FromBody] Product product)
        {
            var status = await productRepository.UpdateAsync(product);
            await cacheService.RemoveAsync("product:all");
            await cacheService.RemoveAsync($"product:{product.Id}");
            return Ok(status);
        }

        [HttpDelete("DeleteProduct/{id}")]
        public async Task<IActionResult> DeleteProduct(int id)
        {
            var status = await productRepository.DeleteAsync(id);
            await cacheService.RemoveAsync("product:all");
            await cacheService.RemoveAsync($"product:{id}");
            return Ok(status);
        }

    }
}
