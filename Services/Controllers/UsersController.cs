using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Repositories;
using Repositories.Dtos;
using Repositories.Models;
using StoreAPI.Services;

namespace StoreAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class UsersController(IUserRepository userRepository,
        ITokenService tokenService,
        IConfiguration configuration) : ControllerBase
    {

        private readonly int graceTime = 10;

        [HttpPost("Login")]
        public async Task<IActionResult> Login(LoginDto credentials)
        {
            if (credentials == null ||
                string.IsNullOrWhiteSpace(credentials.Email) ||
                string.IsNullOrWhiteSpace(credentials.Password))
                throw new ArgumentException("Invalid Credential!");

            var user = await userRepository.LoginAsync(credentials);
            if (user == null)
                throw new ArgumentException("Invalid Credential!");

            return Ok(await GenerateTokenSaveAndResult(user, configuration));
        }

        [HttpPost("RefreshToken")]
        public async Task<IActionResult> RefreshToken()
        {
            var token = Request.Headers["ref-token"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(token))
                return BadRequest("Invalid token!");

            var record = await userRepository.RefreshTokenByTokenAsync(token);
            if (record == null ||
                DateTime.UtcNow > record.ExpiresOn)
            {
                return BadRequest("Invalid token!");
            }

            var user = await userRepository.GetByIdAsync(record.UserId);
            if (user == null)
                return BadRequest("Invalid token!");

            return Ok(await GenerateTokenSaveAndResult(user, configuration));
        }

        [HttpPost("RefreshTokenSafely")]
        public async Task<IActionResult> RefreshTokenSafely()
        {
            var accToken = Request.Headers["acc-token"].FirstOrDefault();
            var refToken = Request.Headers["ref-token"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(accToken) ||
                string.IsNullOrWhiteSpace(refToken))
                return BadRequest("Invalid token!");

            var priciple = tokenService.GetPrincipalFromExpiredToken(
                accToken, configuration);
            if(priciple == null)
                return BadRequest("Invalid token!");

            var record = await userRepository.RefreshTokenByTokenAsync(refToken);
            if (record == null ||
                DateTime.UtcNow > record.ExpiresOn)
            {
                return BadRequest("Invalid token!");
            }

            var user = await userRepository.GetByIdAsync(record.UserId);
            if (user == null)
                return BadRequest("Invalid token!");

            return Ok(await GenerateTokenSaveAndResult(user, configuration));
        }





        private async Task<UserTokenDto> GenerateTokenSaveAndResult(
            User user, IConfiguration configuration)
        {
            var accessToken = tokenService.GenerateAccessToken(user, configuration);
            var refreshToken = tokenService.GenerateRefreshToken();
            await userRepository.UpsertRefreshToken(new RefreshToken
            {
                UserId = user.Id,
                Token = refreshToken,
                ExpiresOn = DateTime.UtcNow.AddMinutes(
                    configuration.GetValue<int>("Jwt:TokenExpirationMinutes")
                    + graceTime)
            });
            return new UserTokenDto(
                user.Id,
                user.FirstName,
                user.LastName,
                user.Email,
                accessToken,
                refreshToken);
        }
    }
}
