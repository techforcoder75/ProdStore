# Full-Stack Enterprise Solution: .NET Core Web API & Angular

![.NET](https://img.shields.io/badge/.NET-8.0%20%7C%209.0-512BD4?style=flat&logo=dotnet)
![Angular](https://img.shields.io/badge/Angular-18%2B-DD0031?style=flat&logo=angular)
![Redis](https://img.shields.io/badge/Redis-Caching-DC382D?style=flat&logo=redis)
![JWT](https://img.shields.io/badge/Security-JWT%20%26%20Refresh%20Tokens-000000?style=flat&logo=jsonwebtokens)

A complete, production-ready reference architecture demonstrating how to build a clean, scalable, and high-performance Web API using **C# and .NET Core**, paired with an **Angular** frontend. 

This repository serves as both a boilerplate and a step-by-step guide covering Clean Architecture, JWT Authentication with Refresh Token rotation, Global Exception Handling, and Distributed Caching with Redis.

---

## Table of Contents
1. [Architecture Overview](#1-architecture-overview)
2. [Creating a Clean Web API (.NET Core)](#2-creating-a-clean-web-api-net-core)
3. [Securing the API: JWT & Refresh Tokens](#3-securing-the-api-jwt--refresh-tokens)
4. [Frontend Integration: Tokens in Angular](#4-frontend-integration-tokens-in-angular)
5. [Global Error Handling](#5-global-error-handling)
6. [Performance Optimization with Redis Cache](#6-performance-optimization-with-redis-cache)
7. [Getting Started](#7-getting-started)

---

## 1. Architecture Overview

```text
┌─────────────────┐      HTTP / Bearer JWT      ┌──────────────────────────────────────┐
│                 │ ──────────────────────────► │           .NET Core Web API          │
│  Angular SPA    │                             │  ┌────────────────────────────────┐  │
│  (Interceptors) │ ◄────────────────────────── │  │  Global Exception Middleware   │  │
└─────────────────┘      401 -> Refresh Flow    │  └───────────────┬────────────────┘  │
                                                │                  ▼                   │
                                                │  ┌────────────────────────────────┐  │
                                                │  │      Application / Domain      │  │
                                                │  └───────┬────────────────┬───────┘  │
                                                └──────────┼────────────────┼──────────┘
                                                           │                │
                                            Cache Hit/Miss ▼                ▼ Persistence
                                                ┌────────────────┐  ┌────────────────┐
                                                │  Redis Cache   │  │   SQL Server   │
                                                └────────────────┘  └────────────────┘
```

---

## 2. Creating a Clean Web API (.NET Core)

To ensure maintainability, testability, and separation of concerns, the backend is structured following **Clean Architecture** principles:

```text
src/
├── Domain/           # Enterprise business rules, Entities, Enums, Exceptions
├── Application/      # Business logic, DTOs, Interfaces, CQRS/Services, Validators
├── Infrastructure/   # EF Core, Database Context, Redis Implementation, Identity
└── WebAPI/           # Controllers/Minimal APIs, Middlewares, Program.cs, Filters
```

### Key Implementation Practices
* **Dependency Inversion:** The `Domain` and `Application` layers have zero dependencies on external frameworks. `Infrastructure` implements interfaces defined in `Application`.
* **DTO Pattern:** Never expose database entities directly to the client. Map entities to Data Transfer Objects (DTOs) to control data shaping and prevent over-posting attacks.
* **Async/Await Everywhere:** All I/O-bound operations (database queries, Redis calls) use asynchronous programming (`Task<T>`) to prevent thread-pool starvation.

---

## 3. Securing the API: JWT & Refresh Tokens

Stateless authentication is achieved using short-lived **Access Tokens (JWT)** paired with long-lived **Refresh Tokens** stored securely in the database (or Redis).

### Authentication Flow
1. **Login:** User submits credentials to `POST /api/auth/login`.
2. **Token Generation:** Server validates credentials and returns:
   * `AccessToken`: Short-lived JWT (e.g., 15 minutes) containing user claims and roles.
   * `RefreshToken`: Cryptographically random string (e.g., valid for 7 days) saved in the database alongside an expiration timestamp.
3. **Authorized Requests:** Client sends `Authorization: Bearer <AccessToken>` in request headers.
4. **Token Rotation:** When the Access Token expires, the client calls `POST /api/auth/refresh` with the expired Access Token and the Refresh Token. The server validates both, revokes the old Refresh Token, and issues a brand-new pair.

### Backend Configuration (`Program.cs`)
```csharp
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.Zero, // Eliminates default 5-min expiration buffer
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:SecretKey"]!))
        };
    });
```

---

## 4. Frontend Integration: Tokens in Angular

On the Angular side, token attachment and silent refreshing are automated using **Functional HTTP Interceptors** (`HttpInterceptorFn`).

### How It Works
1. **Attaching the Token:** Every outgoing HTTP request passes through the `authInterceptor`, which clones the request and appends the `Authorization` header.
2. **Intercepting `401 Unauthorized`:** If the API returns a `401` status code, the interceptor pauses the failed request, calls the `/api/auth/refresh` endpoint, updates local storage/cookies with the new tokens, and retries the original request seamlessly.
3. **Preventing Race Conditions:** Uses RxJS `BehaviorSubject` and `filter`/`take` operators so that if multiple API calls fail simultaneously with `401`, only **one** refresh request is sent to the server while the others queue up and wait for the new token.

### Angular Interceptor Snippet
```typescript
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const authService = inject(AuthService);
  const token = authService.getAccessToken();

  const authReq = token 
    ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) 
    : req;

  return next(authReq).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401 && !req.url.includes('/auth/refresh')) {
        return authService.handle401Error(authReq, next);
      }
      return throwError(() => error);
    })
  );
};
```

---

## 5. Global Error Handling

Instead of cluttering controllers with repetitive `try-catch` blocks, unhandled exceptions are caught centrally using .NET's `IExceptionHandler` (introduced in .NET 8+) and returned using the standardized **RFC 9457 Problem Details** format.

### Implementation (`GlobalExceptionHandler.cs`)
```csharp
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, 
        Exception exception, 
        CancellationToken cancellationToken)
    {
        logger.LogError(exception, "Unhandled exception occurred: {Message}", exception.Message);

        var (statusCode, title) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Resource Not Found"),
            ValidationException => (StatusCodes.Status400BadRequest, "Validation Error"),
            UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Unauthorized"),
            _ => (StatusCodes.Status500InternalServerError, "Internal Server Error")
        };

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = exception.Message,
            Instance = httpContext.Request.Path
        };

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }
}
```
*Registered in `Program.cs` via `builder.Services.AddExceptionHandler<GlobalExceptionHandler>();` and `app.UseExceptionHandler();`.*

---

## 6. Performance Optimization with Redis Cache

To reduce database load and sub-millisecond response times for frequently read data, the **Cache-Aside Pattern** is implemented using `IDistributedCache` backed by **Redis**.

### Cache-Aside Flow
1. Request arrives for data (e.g., `GET /api/products`).
2. Service checks Redis using a deterministic cache key (`products:all`).
3. **Cache Hit:** Deserialize JSON from Redis and return immediately (bypassing SQL Server).
4. **Cache Miss:** Query the database, serialize the result to JSON, store it in Redis with an expiration policy (TTL), and return the data.
5. **Cache Invalidation:** Whenever a `POST`, `PUT`, or `DELETE` operation modifies the data, the corresponding Redis key is removed to prevent stale reads.

### Service Implementation Example
```csharp
public async Task<IEnumerable<ProductDto>> GetAllProductsAsync()
{
    const string cacheKey = "products:all";
    
    // 1. Check Redis Cache
    var cachedData = await _cache.GetStringAsync(cacheKey);
    if (!string.IsNullOrEmpty(cachedData))
    {
        return JsonSerializer.Deserialize<IEnumerable<ProductDto>>(cachedData)!;
    }

    // 2. Fetch from Database on Cache Miss
    var products = await _repository.GetAllAsync();

    // 3. Populate Redis Cache with 10-minute expiration
    var cacheOptions = new DistributedCacheEntryOptions
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
        SlidingExpiration = TimeSpan.FromMinutes(2)
    };
    
    await _cache.SetStringAsync(cacheKey, JsonSerializer.Serialize(products), cacheOptions);

    return products;
}
```

---

## 7. Getting Started

### Prerequisites
* [.NET 8.0 SDK](https://dotnet.microsoft.com/download) or later
* [Node.js (v20+)](https://nodejs.org/) & [Angular CLI](https://angular.dev/)
* [Docker Desktop](https://www.docker.com/products/docker-desktop/) (for running Redis & SQL Server locally)

### 1. Start Infrastructure (Redis & Database)
Run Redis locally via Docker:
```bash
docker run --name local-redis -p 6379:6379 -d redis:alpine
```

### 2. Run the .NET Web API
```bash
cd src/WebAPI
dotnet restore
dotnet ef database update
dotnet run
```
*Swagger UI will be available at `https://localhost:5001/swagger`.*

### 3. Run the Angular Client
```bash
cd client/angular-app
npm install
ng serve
```
*Navigate to `http://localhost:4200`.*

---

## License
Distributed under the MIT License. See `LICENSE` for more information.
