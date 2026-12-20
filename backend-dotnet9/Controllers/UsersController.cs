// Controllers/UsersController.cs

using backend_dotnet9.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend_dotnet9.Controllers;

[ApiController]
[Route("api/user")]
public class UsersController : ControllerBase
{
    private readonly MongoDbService _mongoDb;
    private readonly string _uploadsRoot;

    public UsersController(MongoDbService mongoDb, IWebHostEnvironment env)
    {
        _mongoDb = mongoDb;
        _uploadsRoot = Path.Combine(env.ContentRootPath, "uploads");
        Directory.CreateDirectory(_uploadsRoot);
    }

    public sealed class DeleteImageRequest
    {
        public string? Image { get; set; }
    }

    public sealed class UserFormRequest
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

    public sealed class UpdatePasswordRequest
    {
        public string? Password { get; set; }
    }

    private async Task<string?> SaveUploadedFileAsync(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            return null;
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

    private static FilterDefinition<BsonDocument> BuildUserIdFilter(string id)
    {
        var builder = Builders<BsonDocument>.Filter;
        return ObjectId.TryParse(id, out var oid)
            ? builder.Eq("_id", oid)
            : builder.Eq("_id", id);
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

    // POST /api/user/delete-image
    [HttpPost("delete-image")]
    public IActionResult PostDeleteImage([FromBody] DeleteImageRequest req)
    {
        var filePath = req.Image;
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Ok(new { message = "File not found" });
        }

        try
        {
            var resolvedPath = Path.IsPathRooted(filePath)
                ? filePath
                : Path.Combine(Directory.GetCurrentDirectory(), filePath.TrimStart('/', '\\'));

            if (!System.IO.File.Exists(resolvedPath))
            {
                return Ok(new { message = "File not found" });
            }

            System.IO.File.Delete(resolvedPath);
            return Ok(new { message = "File deleted successfully" });
        }
        catch (Exception ex)
        {
            return Ok(new { message = "Error deleting file", error = ex.Message });
        }
    }

    // GET /api/user/getallusers
    [HttpGet("getallusers")]
    public async Task<IActionResult> GetAllUsers()
    {
        Console.WriteLine("Im at usercontroller - line 73 - GETALLUSERS ");
        try
        {
            var allUsers = await _mongoDb.RawUsers
                .Find(Builders<BsonDocument>.Filter.Empty)
                .Sort(Builders<BsonDocument>.Sort.Descending("updatedAt"))
                .Limit(12)
                .ToListAsync();

            Console.WriteLine($"Im at usercontroller - line 81 - GETALLUSERS - allusers.length: {allUsers.Count}");
            return StatusCode(200, new
            {
                success = true,
                data = allUsers.Select(SerializeDoc).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching users data",
                error = ex.Message
            });
        }
    }

    // GET /api/user/uemailcheck/{uemail}
    [HttpGet("uemailcheck/{uemail}")]
    public async Task<IActionResult> GetUserEmailCheck(string uemail)
    {
        Console.WriteLine(uemail);
        try
        {
            var filter = Builders<BsonDocument>.Filter.Or(
                Builders<BsonDocument>.Filter.Eq("uemail", uemail),
                Builders<BsonDocument>.Filter.Eq("email", uemail)
            );

            var matches = await _mongoDb.RawUsers.Find(filter).ToListAsync();
            return Ok(matches.Select(SerializeDoc).ToList());
        }
        catch (Exception)
        {
            return StatusCode(403, "Error in Finding the Doc");
        }
    }

    // GET /api/user/getuserbyid/{userid}
    [HttpGet("getuserbyid/{userid}")]
    public async Task<IActionResult> GetUserById(string userid)
    {
        Console.WriteLine(userid);
        try
        {
            var user = await _mongoDb.RawUsers
                .Find(BuildUserIdFilter(userid))
                .FirstOrDefaultAsync();

            Console.WriteLine($"Estoy en userController - GETUSERBYID - line 122 -data:{user}");
            if (user is null)
            {
                return StatusCode(403, "Error in Finding the Doc");
            }

            return Ok(SerializeDoc(user));
        }
        catch (Exception)
        {
            return StatusCode(403, "Error in Finding the Doc");
        }
    }

    // PUT /api/user/updateuser/{userid}
    [HttpPut("updateuser/{userid}")]
    public async Task<IActionResult> GetUserByIdAndUpdate(string userid, [FromBody] UserFormRequest req)
    {
        try
        {
            if (!ObjectId.TryParse(userid, out _))
            {
                return StatusCode(400, "No record with given Id ");
            }

            Console.WriteLine($"estoy en GetUserByIdAndUpdate - findByIdAndUpdate - line 151 -req.params.id:{userid}");
            Console.WriteLine($"estoy en GetUserByIdAndUpdate - findByIdAndUpdate - line 152 -req.body.fullName:{req.FullName}");

            var update = Builders<BsonDocument>.Update
                .Set("fullName", req.FullName != null ? (BsonValue)req.FullName : BsonNull.Value)
                .Set("email", req.Email != null ? (BsonValue)req.Email : BsonNull.Value)
                .Set("password", req.Password != null ? (BsonValue)req.Password : BsonNull.Value)
                .Set("ide", req.Ide != null ? (BsonValue)req.Ide : BsonNull.Value)
                .Set("phoneNumber", req.PhoneNumber != null ? (BsonValue)req.PhoneNumber : BsonNull.Value)
                .Set("role", req.Role != null ? (BsonValue)req.Role : BsonNull.Value)
                .Set("image", req.Image != null ? (BsonValue)req.Image : BsonNull.Value)
                .Set("updatedAt", DateTime.UtcNow);

            var options = new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            };

            var updated = await _mongoDb.RawUsers.FindOneAndUpdateAsync(BuildUserIdFilter(userid), update, options);
            if (updated is not null)
            {
                Console.WriteLine($"Line 167 - GetUserByIdAndUpdate - Booking updated successfully: {updated}");
                return StatusCode(200, new { message = "Booking updated successfully", data = SerializeDoc(updated) });
            }

            Console.WriteLine("Booking not found");
            return StatusCode(401, new { message = "Booking Not updated successfully" });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in Update User : {ex}");
            return StatusCode(500, new { message = $"Error in Update User : {ex.Message}" });
        }
    }

    // PUT /api/user/updateuserNewImage/{userid}
    [HttpPut("updateuserNewImage/{userid}")]
    public async Task<IActionResult> GetUserByIdAndUpdateNewImage(string userid, [FromForm] UserFormRequest req, IFormFile? image)
    {
        try
        {
            Console.WriteLine($"estoy en GetUserByIdAndUpdateNewImage  - line 187 newId:{userid}");
            if (!ObjectId.TryParse(userid, out _))
            {
                return StatusCode(400, "No record with given Id ");
            }

            var uploaded = image ?? req.File;
            var savedPath = await SaveUploadedFileAsync(uploaded) ?? req.Image ?? string.Empty;

            Console.WriteLine($"estoy en GetUserByIdAndUpdateNewImage - line 193 -req.params.id:{userid}");

            var update = Builders<BsonDocument>.Update
                .Set("fullName", req.FullName != null ? (BsonValue)req.FullName : BsonNull.Value)
                .Set("email", req.Email != null ? (BsonValue)req.Email : BsonNull.Value)
                .Set("password", req.Password != null ? (BsonValue)req.Password : BsonNull.Value)
                .Set("ide", req.Ide != null ? (BsonValue)req.Ide : BsonNull.Value)
                .Set("role", req.Role != null ? (BsonValue)req.Role : BsonNull.Value)
                .Set("phoneNumber", req.PhoneNumber != null ? (BsonValue)req.PhoneNumber : BsonNull.Value)
                .Set("image", savedPath)
                .Set("updatedAt", DateTime.UtcNow);

            var options = new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            };

            var updated = await _mongoDb.RawUsers.FindOneAndUpdateAsync(BuildUserIdFilter(userid), update, options);
            if (updated is not null)
            {
                return StatusCode(200, new { message = "User updated successfully", data = SerializeDoc(updated) });
            }

            return StatusCode(401, new { message = "User Not updated successfully" });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in Update User : {ex}");
            return StatusCode(500, new { message = $"Error in Update User : {ex.Message}" });
        }
    }

    // GET /api/user/profile/{userid}
    [HttpGet("profile/{userid}")]
    public async Task<IActionResult> GetProfileData(string userid)
    {
        try
        {
            var user = await _mongoDb.RawUsers
                .Find(BuildUserIdFilter(userid))
                .FirstOrDefaultAsync();

            if (user is null)
            {
                return StatusCode(403, "Error in Finding the Doc");
            }

            return Ok(SerializeDoc(user));
        }
        catch (Exception)
        {
            return StatusCode(403, "Error in Finding the Doc");
        }
    }

    // PUT /api/user/updatepassword/{id}
    [HttpPut("updatepassword/{id}")]
    public async Task<IActionResult> PutUpdatePassword(string id, [FromBody] UpdatePasswordRequest req)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(req.Password))
            {
                return StatusCode(401, new { message = "Password Not updated successfully" });
            }

            var hashedPassword = BCrypt.Net.BCrypt.HashPassword(req.Password, 10);

            var update = Builders<BsonDocument>.Update
                .Set("password", hashedPassword)
                .Set("updatedAt", DateTime.UtcNow);

            var options = new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            };

            var updated = await _mongoDb.RawUsers.FindOneAndUpdateAsync(BuildUserIdFilter(id), update, options);
            if (updated is not null)
            {
                return StatusCode(200, new { message = "Password updated successfully", updatedUserPassword = SerializeDoc(updated) });
            }

            Console.WriteLine("User not found");
            return StatusCode(401, new { message = "Password Not updated successfully" });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating Booking: {ex}");
            return StatusCode(500, new { message = $"Error updating password: {ex.Message}" });
        }
    }

    // DELETE /api/user/delete-user/{id}
    [HttpDelete("delete-user/{id}")]
    public async Task<IActionResult> DeleteUser(string id)
    {
        try
        {
            await _mongoDb.RawUsers.FindOneAndDeleteAsync(BuildUserIdFilter(id));
            return StatusCode(200, new { message = "House Deleted Successfully" });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"delete House api issue : {ex.Message}", error = ex.Message });
        }
    }
}