// Controllers/AuthController.cs

using backend_dotnet9.Models;
using backend_dotnet9.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend_dotnet9.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly MongoDbService _mongoDb;
    private readonly TokenService _tokenService;
    private readonly string _uploadsRoot;

    public AuthController(MongoDbService mongoDb, TokenService tokenService, IWebHostEnvironment env)
    {
        _mongoDb = mongoDb;
        _tokenService = tokenService;
        _uploadsRoot = Path.Combine(env.ContentRootPath, "uploads");
        Directory.CreateDirectory(_uploadsRoot);
    }

    public sealed class SignUpFormRequest
    {
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? Password { get; set; }
        public string? Ide { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Role { get; set; }
        public string? Image { get; set; }
        public IFormFile? File { get; set; }
    }

    public sealed class LoginRequest
    {
        public string? Email { get; set; }
        public string? Password { get; set; }
    }

    private async Task<string> SaveUploadedFileAsync(IFormFile? file, string fallbackPath = "/uploads/default-user.jpg")
    {
        if (file is null || file.Length == 0)
        {
            return fallbackPath;
        }

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".jpg";
        }

        var fileName = $"user-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(_uploadsRoot, fileName);

        await using var stream = new FileStream(fullPath, FileMode.Create);
        await file.CopyToAsync(stream);

        return Path.Combine("uploads", fileName).Replace("\\", "/");
    }

    private static object SerializeDoc(BsonDocument doc)
    {
        var dict = new Dictionary<string, object?>();
        foreach (var element in doc.Elements)
        {
            dict[element.Name] = ConvertBsonValue(element.Value);
        }
        return dict;
    }

    private static object? ConvertBsonValue(BsonValue value)
    {
        return value.BsonType switch
        {
            BsonType.Null or BsonType.Undefined => null,
            BsonType.ObjectId => value.AsObjectId.ToString(),
            BsonType.String => value.AsString,
            BsonType.Boolean => value.AsBoolean,
            BsonType.Int32 => value.AsInt32,
            BsonType.Int64 => value.AsInt64,
            BsonType.Double => value.AsDouble,
            BsonType.Decimal128 => value.ToDecimal(),
            BsonType.DateTime => value.ToUniversalTime(),
            BsonType.Array => value.AsBsonArray.Select(ConvertBsonValue).ToList(),
            BsonType.Document => SerializeDoc(value.AsBsonDocument),
            _ => value.ToString()
        };
    }

    // POST /api/auth/signUp
    [HttpPost("signUp")]
    public async Task<IActionResult> SignUp([FromForm] SignUpFormRequest req, IFormFile? image)
    {
        try
        {
            var uploadedFile = image ?? req.File;
            var imagePath = await SaveUploadedFileAsync(uploadedFile, req.Image ?? "/uploads/default-user.jpg");
            Console.WriteLine($"Estoy en PackController - line 15 - req.file.path:  {imagePath}");

            Console.WriteLine($"Estoy en authController - line 19 - signUp controller - body fullName={req.FullName}, email={req.Email}, role={req.Role}");

            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
            {
                return StatusCode(200, new { message = "Email and password not present" });
            }

            var emailExists = await _mongoDb.RawUsers
                .Find(Builders<BsonDocument>.Filter.Eq("email", req.Email))
                .FirstOrDefaultAsync();

            Console.WriteLine($"Estoy en  authController - line 34 - emailExists:  {emailExists}");

            if (emailExists is not null)
            {
                Console.WriteLine($"Estoy en  authController -Dentro de emailExist- line 25 - emailExists:  {emailExists}");
                return StatusCode(200, new { message = "Email already exits" });
            }

            var hashedPassword = BCrypt.Net.BCrypt.HashPassword(req.Password, 10);
            var now = DateTime.UtcNow;

            var newUserDoc = new BsonDocument
            {
                ["_id"] = ObjectId.GenerateNewId(),
                ["fullName"] = req.FullName != null ? (BsonValue)req.FullName : BsonNull.Value,
                ["email"] = req.Email,
                ["password"] = hashedPassword,
                ["ide"] = req.Ide != null ? (BsonValue)req.Ide : BsonNull.Value,
                ["phoneNumber"] = req.PhoneNumber != null ? (BsonValue)req.PhoneNumber : BsonNull.Value,
                ["role"] = req.Role != null ? (BsonValue)req.Role : BsonNull.Value,
                ["image"] = imagePath,
                ["createdAt"] = now,
                ["updatedAt"] = now
            };

            await _mongoDb.RawUsers.InsertOneAsync(newUserDoc);

            var serializedUser = SerializeDoc(newUserDoc);
            return StatusCode(200, new
            {
                newUser = serializedUser,
                message = "User Register Successfully .."
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new
            {
                success = false,
                message = $"Register api issue : {ex.Message}",
                error = ex.Message
            });
        }
    }

    // POST /api/auth/login
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        try
        {
            Console.WriteLine($"Estoy en authController - line 58 - login controller - email: {req.Email}");
            Console.WriteLine($"Estoy en authController - line 63, email: {req.Email}");
            Console.WriteLine($"Estoy en authController - line 64, password: {req.Password}");

            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
            {
                return StatusCode(200, new { message = "User does not exists" });
            }

            var userDoc = await _mongoDb.RawUsers
                .Find(Builders<BsonDocument>.Filter.Eq("email", req.Email))
                .FirstOrDefaultAsync();

            if (userDoc is null)
            {
                Console.WriteLine("Estoy en authcontroller - login - line 71 - not user");
                return StatusCode(200, new { message = "User does not exists" });
            }

            var storedPassword = userDoc.GetValue("password", BsonNull.Value).IsString
                ? userDoc["password"].AsString
                : string.Empty;

            bool isMatchedPassword = false;
            if (!string.IsNullOrEmpty(storedPassword))
            {
                if (storedPassword.StartsWith("$2a$") || storedPassword.StartsWith("$2b$") || storedPassword.StartsWith("$2y$"))
                {
                    isMatchedPassword = BCrypt.Net.BCrypt.Verify(req.Password, storedPassword);
                }
                else
                {
                    isMatchedPassword = storedPassword == req.Password;
                }
            }

            if (!isMatchedPassword)
            {
                Console.WriteLine("Estoy en authController - login - line 80 - mensajeNotOk: Invalid Credentials .....");
                return StatusCode(200, new { message = "Invalid Credentials!, Incorrect Password .." });
            }

            var userId = userDoc["_id"].IsObjectId
                ? userDoc["_id"].AsObjectId.ToString()
                : userDoc["_id"].ToString() ?? string.Empty;

            var role = userDoc.TryGetValue("role", out var roleVal) && roleVal.IsString
                ? roleVal.AsString
                : "user";

            var token = _tokenService.GenerateToken(new User
            {
                Id = userId,
                Email = req.Email,
                Role = role
            });

            return StatusCode(200, new
            {
                user = SerializeDoc(userDoc),
                token,
                message = "Login Successful"
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(500, new
            {
                success = false,
                message = $"Login api issue : {ex.Message}",
                error = ex.Message
            });
        }
    }

    // GET /api/auth/getoneadmin
    [HttpGet("getoneadmin")]
    public async Task<IActionResult> GetOneAdmin()
    {
        Console.WriteLine("Estoy en authcontroller - getOneAdmin - line 114 - ");
        try
        {
            var haveAdmin = await _mongoDb.RawUsers
                .Find(Builders<BsonDocument>.Filter.Eq("role", "Admin"))
                .ToListAsync();

            if (haveAdmin.Count > 0)
            {
                var numberOfAdmins = haveAdmin.Count;
                Console.WriteLine($"Estoy en authcontroller - getOneAdmin - line 122 - haveAdmin found: {haveAdmin.Count}");
                return StatusCode(200, new { data = numberOfAdmins });
            }

            const string haveAdminFalse = "false";
            Console.WriteLine($"Register api issue, IsAdmin not found .. !, maybe Not Data in Database. haveAdmin:{haveAdmin.Count}");
            return StatusCode(200, new
            {
                message = "Register api issue, Admin not found .. !, maybe Not Data in Database.",
                haveAdmin = haveAdminFalse
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new
            {
                message = $"Register api issue : {ex.Message}",
                error = ex.Message
            });
        }
    }
}