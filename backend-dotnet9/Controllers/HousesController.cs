// Controllers/HousesController.cs

using backend_dotnet9.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using System.Text.RegularExpressions;

namespace backend_dotnet9.Controllers;

[ApiController]
[Route("api/house")]
public class HousesController : ControllerBase
{
    private readonly MongoDbService _mongoDb;
    private readonly string _uploadsRoot;

    public HousesController(MongoDbService mongoDb, IWebHostEnvironment env)
    {
        _mongoDb = mongoDb;
        _uploadsRoot = Path.Combine(env.ContentRootPath, "uploads");
        Directory.CreateDirectory(_uploadsRoot);
    }

    public sealed class DeleteImageRequest
    {
        public string? Image { get; set; }
    }

    public sealed class HouseFormRequest
    {
        public string? HouseCode { get; set; }
        public string? OwnerId { get; set; }
        public string? OwnerFullname { get; set; }
        public string? OwnerEmail { get; set; }
        public string? Description { get; set; }
        public string? Booked { get; set; }
        public string? Pincode { get; set; }
        public string? State { get; set; }
        public string? City { get; set; }
        public string? Street { get; set; }
        public string? Landmark { get; set; }
        public string? TotalRooms { get; set; }
        public string? LegalDocuments { get; set; }
        public string? RentPrice { get; set; }
        public string? Image { get; set; }
        public IFormFile? File { get; set; }
    }

    public sealed class UpdateHouseBookedRequest
    {
        public bool? Booked { get; set; }
    }

    private async Task<string> SaveUploadedFileAsync(IFormFile? file, string fallbackPath = "/uploads/default-house.jpg")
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

        var fileName = $"house-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(_uploadsRoot, fileName);

        await using var stream = new FileStream(fullPath, FileMode.Create);
        await file.CopyToAsync(stream);

        return Path.Combine("uploads", fileName).Replace("\\", "/");
    }

private static FilterDefinition<BsonDocument> BuildHouseCodeFilter(string houseCode)
{
    var escaped = Regex.Escape(houseCode.Trim());
    var regex = new BsonRegularExpression($"^{escaped}$", "i");
    var builder = Builders<BsonDocument>.Filter;

    return builder.Or(
        builder.Regex("houseCode", regex),
        builder.Regex("house_code", regex),
        builder.Regex("code", regex)
    );
}
    private static bool ParseBool(string? raw, bool defaultValue = false)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return defaultValue;
        }

        return raw.Trim().ToLowerInvariant() is "true" or "1" or "yes";
    }

    private static BsonValue ParseBsonIdOrString(string value)
    {
        return ObjectId.TryParse(value, out var oid) ? (BsonValue)oid : (BsonValue)value;
    }

    private static FilterDefinition<BsonDocument> BuildHouseIdFilter(string id)
    {
        var builder = Builders<BsonDocument>.Filter;
        return ObjectId.TryParse(id, out var oid)
            ? builder.Eq("_id", oid)
            : builder.Eq("_id", id);
    }

    private static FilterDefinition<BsonDocument> BuildOwnerFilter(string ownerId)
    {
        var builder = Builders<BsonDocument>.Filter;
        var values = new List<BsonValue> { ownerId };
        if (ObjectId.TryParse(ownerId, out var oid))
        {
            values.Add(oid);
        }

        return builder.In("ownerId", values);
    }

    private static FilterDefinition<BsonDocument> BuildBookedFilter(bool booked)
    {
        var builder = Builders<BsonDocument>.Filter;
        var bookedText = booked ? "true" : "false";
        return builder.Or(
            builder.Eq("booked", booked),
            builder.Eq("booked", bookedText)
        );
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

    // POST /api/house/createhouse
    [HttpPost("createhouse")]
    public async Task<IActionResult> PostCreateHouse([FromForm] HouseFormRequest req, IFormFile? image)
    {
        try
        {
            var uploadedFile = image ?? req.File;
            var imagePath = await SaveUploadedFileAsync(uploadedFile, "/uploads/default-house.jpg");
            Console.WriteLine($"Estoy en HouseController - line 12 - imagePath: {imagePath}");

            if (!string.IsNullOrWhiteSpace(req.HouseCode))
            {
                var exists = await _mongoDb.RawHouses
                    .Find(Builders<BsonDocument>.Filter.Eq("houseCode", req.HouseCode))
                    .AnyAsync();
                if (exists)
                {
                    return StatusCode(401, new { message = "houseCode already exits" });
                }
            }

            var newDoc = new BsonDocument
            {
                ["houseCode"] = req.HouseCode != null ? (BsonValue)req.HouseCode : BsonNull.Value,
                ["ownerId"] = req.OwnerId != null ? ParseBsonIdOrString(req.OwnerId) : BsonNull.Value,
                ["ownerfullname"] = req.OwnerFullname != null ? (BsonValue)req.OwnerFullname : BsonNull.Value,
                ["owneremail"] = req.OwnerEmail != null ? (BsonValue)req.OwnerEmail : BsonNull.Value,
                ["description"] = req.Description != null ? (BsonValue)req.Description : BsonNull.Value,
                ["booked"] = ParseBool(req.Booked, false),
                ["pincode"] = req.Pincode != null ? (BsonValue)req.Pincode : BsonNull.Value,
                ["state"] = req.State != null ? (BsonValue)req.State : BsonNull.Value,
                ["city"] = req.City != null ? (BsonValue)req.City : BsonNull.Value,
                ["street"] = req.Street != null ? (BsonValue)req.Street : BsonNull.Value,
                ["landmark"] = req.Landmark != null ? (BsonValue)req.Landmark : BsonNull.Value,
                ["totalRooms"] = req.TotalRooms != null ? (BsonValue)req.TotalRooms : BsonNull.Value,
                ["legalDocuments"] = req.LegalDocuments != null ? (BsonValue)req.LegalDocuments : BsonNull.Value,
                ["RentPrice"] = req.RentPrice != null ? (BsonValue)req.RentPrice : BsonNull.Value,
                ["createdAt"] = DateTime.UtcNow,
                ["image"] = imagePath
            };

            await _mongoDb.RawHouses.InsertOneAsync(newDoc);

            return StatusCode(200, new
            {
                NewHouse = SerializeDoc(newDoc),
                message = "House Created Successfully .."
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = $"create house api issue : {ex.Message}", error = ex.Message });
        }
    }

    // POST /api/house/delete-image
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

    // GET /api/house/listAllHouses
    [HttpGet("listAllHouses")]
    public async Task<IActionResult> GetListAllHouses()
    {
        Console.WriteLine("Estoy en HouseController - line 247 - GetListAllHouses");
        try
        {
            var houses = await _mongoDb.RawHouses
                .Find(Builders<BsonDocument>.Filter.Empty)
                .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
                .Limit(12)
                .ToListAsync();

            if (houses.Count > 0)
            {
                return StatusCode(200, new
                {
                    success = true,
                    data = houses.Select(SerializeDoc).ToList()
                });
            }

            return StatusCode(401, new { success = false });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"get all Houses api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/house/GetListAllHousesByOwnerId/{ownerId}
    [HttpGet("GetListAllHousesByOwnerId/{ownerId}")]
    public async Task<IActionResult> GetListAllHousesByOwnerId(string ownerId)
    {
        Console.WriteLine("Estoy en HouseController - line 286 - GetListAllHousesyOwnerId");
        try
        {
            if (string.IsNullOrWhiteSpace(ownerId))
            {
                return StatusCode(400, new { message = "ownerId is required to fetch houses by owner" });
            }

            var houses = await _mongoDb.RawHouses
                .Find(BuildOwnerFilter(ownerId))
                .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
                .Limit(12)
                .ToListAsync();

            var serialized = houses.Select(SerializeDoc).ToList();
            return StatusCode(200, new
            {
                message = "All Houses fetched successfully for owner Id",
                total = serialized.Count,
                houses = serialized
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"get all Houses api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/house/listAllHousesBookedFalse
    [HttpGet("listAllHousesBookedFalse")]
    public async Task<IActionResult> GetListAllHousesBookedFalse()
    {
        Console.WriteLine("Estoy en BookingController - GetListAllBookingsBookedfalse - line 272 - ");
        try
        {
            var houses = await _mongoDb.RawHouses
                .Find(BuildBookedFilter(false))
                .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
                .Limit(12)
                .ToListAsync();

            var serialized = houses.Select(SerializeDoc).ToList();
            return StatusCode(200, new
            {
                message = "All Bookings fetched successfully",
                total = serialized.Count,
                houses = serialized
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new { message = $"get all Bookings api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/house/listAllbyOwnerBfalse/{ownerId}
    [HttpGet("listAllbyOwnerBfalse/{ownerId}")]
    public async Task<IActionResult> GetListAllHousesByOwnerBfalse(string ownerId)
    {
        Console.WriteLine("Estoy en HousesController - line 344 - GetListAllHousesBookedFalse");
        try
        {
            if (string.IsNullOrWhiteSpace(ownerId))
            {
                return StatusCode(400, new { message = "ownerId is required to fetch houses by owner" });
            }

            var filter = Builders<BsonDocument>.Filter.And(
                BuildOwnerFilter(ownerId),
                BuildBookedFilter(false)
            );

            var houses = await _mongoDb.RawHouses
                .Find(filter)
                .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
                .Limit(12)
                .ToListAsync();

            var serialized = houses.Select(SerializeDoc).ToList();
            return StatusCode(200, new
            {
                message = "All Houses fetched successfully for owner and booked: false",
                total = serialized.Count,
                availableHousesRaw = serialized
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"get all Houses api issue : {ex.Message}", error = ex.Message });
        }
    }


    // GET /api/house/available-by-code/{houseCode}
[HttpGet("available-by-code/{houseCode}")]
public async Task<IActionResult> GetAvailableByCode(string houseCode)
{
    var normalizedCode = Uri.UnescapeDataString(houseCode ?? string.Empty).Trim();
    if (string.IsNullOrWhiteSpace(normalizedCode))
    {
        return BadRequest(new
        {
            message = "houseCode is required",
            available = false,
            house = (object?)null
        });
    }
    Console.WriteLine("Estoy en HouseController - line 393 - available-by-code - houseCode:  " + houseCode);
    try
    {
        var filter = Builders<BsonDocument>.Filter.And(
            BuildHouseCodeFilter(normalizedCode),
            BuildBookedFilter(false)
        );

        var house = await _mongoDb.RawHouses
            .Find(filter)
            .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
            .FirstOrDefaultAsync();

        if (house is null)
        {
            return NotFound(new
            {
                message = $"No available house found with code '{normalizedCode}'",
                available = false,
                houseCode = normalizedCode,
                house = (object?)null
            });
        }

        var serialized = SerializeDoc(house);
        return Ok(new
        {
            message = "Available house fetched successfully",
            available = true,
            houseCode = normalizedCode,
            house = serialized
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine(ex);
        return StatusCode(500, new
        {
            message = $"available-by-code api issue : {ex.Message}",
            available = false,
            error = ex.Message
        });
    }
}


    // GET /api/house/listAllbyOwnerBtrue/{ownerId}
    [HttpGet("listAllbyOwnerBtrue/{ownerId}")]
    public async Task<IActionResult> GetListAllHousesByOwnerBtrue(string ownerId)
    {
        try
        {
            Console.WriteLine("Estoy en HouseController - line 366 - GetListAllHousesByOwnerBtrue");
            if (string.IsNullOrWhiteSpace(ownerId))
            {
                return StatusCode(400, new { message = "ownerId is required to fetch houses by owner" });
            }

            var filter = Builders<BsonDocument>.Filter.And(
                BuildOwnerFilter(ownerId),
                BuildBookedFilter(true)
            );

            var houses = await _mongoDb.RawHouses
                .Find(filter)
                .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
                .Limit(12)
                .ToListAsync();

            var serialized = houses.Select(SerializeDoc).ToList();
            return StatusCode(200, new
            {
                message = "Houses fetched successfully for owner and booked: true",
                total = serialized.Count,
                houses = serialized
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error fetching houses by owner: {ex}");
            return StatusCode(500, new { message = $"get houses by owner api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/house/get-single-House/{id}
    [HttpGet("get-single-House/{id}")]
    public async Task<IActionResult> GetSingleHouse(string id)
    {
        try
        {
            var house = await _mongoDb.RawHouses
                .Find(BuildHouseIdFilter(id))
                .FirstOrDefaultAsync();

            if (house is null)
            {
                return StatusCode(404, new { message = "House not found" });
            }

            return StatusCode(200, new
            {
                message = "Single House Fetched Successfully",
                house = SerializeDoc(house)
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(500, new { message = $"get single House api issue : {ex.Message}", error = ex.Message });
        }
    }

    // DELETE /api/house/delete-house/{id}
    [HttpDelete("delete-house/{id}")]
    public async Task<IActionResult> DeleteHouse(string id)
    {
        try
        {
            await _mongoDb.RawHouses.FindOneAndDeleteAsync(BuildHouseIdFilter(id));
            return StatusCode(200, new { message = "House Deleted Successfully" });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(401, new { message = $"delete House api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/house/update-house/{id}
    [HttpPut("update-house/{id}")]
    public async Task<IActionResult> PutUpdateHouse(string id, [FromForm] HouseFormRequest req, IFormFile? image)
    {
        try
        {
            var uploadedFile = image ?? req.File;
            var imagePath = await SaveUploadedFileAsync(uploadedFile, req.Image ?? "/uploads/default-house.jpg");

            var update = Builders<BsonDocument>.Update
                .Set("houseCode", req.HouseCode != null ? (BsonValue)req.HouseCode : BsonNull.Value)
                .Set("ownerId", req.OwnerId != null ? ParseBsonIdOrString(req.OwnerId) : BsonNull.Value)
                .Set("description", req.Description != null ? (BsonValue)req.Description : BsonNull.Value)
                .Set("booked", ParseBool(req.Booked, false))
                .Set("pincode", req.Pincode != null ? (BsonValue)req.Pincode : BsonNull.Value)
                .Set("state", req.State != null ? (BsonValue)req.State : BsonNull.Value)
                .Set("city", req.City != null ? (BsonValue)req.City : BsonNull.Value)
                .Set("street", req.Street != null ? (BsonValue)req.Street : BsonNull.Value)
                .Set("landmark", req.Landmark != null ? (BsonValue)req.Landmark : BsonNull.Value)
                .Set("totalRooms", req.TotalRooms != null ? (BsonValue)req.TotalRooms : BsonNull.Value)
                .Set("legalDocuments", req.LegalDocuments != null ? (BsonValue)req.LegalDocuments : BsonNull.Value)
                .Set("RentPrice", req.RentPrice != null ? (BsonValue)req.RentPrice : BsonNull.Value)
                .Set("image", imagePath);

            var options = new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            };

            var updatedHouse = await _mongoDb.RawHouses.FindOneAndUpdateAsync(BuildHouseIdFilter(id), update, options);
            if (updatedHouse is not null)
            {
                return StatusCode(200, new
                {
                    message = "House updated successfully",
                    updatedHouse = SerializeDoc(updatedHouse)
                });
            }

            return StatusCode(401, new { message = "House Not updated successfully" });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating House: {ex}");
            return StatusCode(500, new { message = $"update House api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/house/update-housebooked/{id}
    [HttpPut("update-housebooked/{id}")]
    public async Task<IActionResult> PutUpdateHouseBooked(string id, [FromBody] UpdateHouseBookedRequest req)
    {
        try
        {
          Console.WriteLine($"Estoy en HouseController - line 501 -PutUpdateHouseBooked - id: {id}");  
            if (string.IsNullOrWhiteSpace(id))
            {
                return StatusCode(400, new { message = "House id is required" });
            }

            if (req.Booked is null)
            {
                return StatusCode(400, new { message = "Booked status is required" });
            }

            Console.WriteLine($"Estoy en HouseController - line 512 -PutUpdateHouseBooked - req.Booked: {req.Booked}");
            var update = Builders<BsonDocument>.Update.Set("booked", req.Booked.Value);
            var options = new FindOneAndUpdateOptions<BsonDocument>
            
            {
                ReturnDocument = ReturnDocument.After
            };

            var updatedHouseBooked = await _mongoDb.RawHouses.FindOneAndUpdateAsync(BuildHouseIdFilter(id), update, options);
            if (updatedHouseBooked is not null)
            {
                return StatusCode(200, new
                {
                    message = "House updated successfully",
                    updatedHousebooked = SerializeDoc(updatedHouseBooked)
                });
            }

            return StatusCode(404, new { message = "House not found" });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating House: {ex}");
            return StatusCode(500, new { message = $"update House booked api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/house/update-houseOLdImage/{id}
    [HttpPut("update-houseOLdImage/{id}")]
    public async Task<IActionResult> PutUpdateHouseOldImage(string id, [FromBody] HouseFormRequest req)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return StatusCode(400, new { message = "House id is required" });
            }

            var update = Builders<BsonDocument>.Update
                .Set("houseCode", req.HouseCode != null ? (BsonValue)req.HouseCode : BsonNull.Value)
                .Set("ownerId", req.OwnerId != null ? ParseBsonIdOrString(req.OwnerId) : BsonNull.Value)
                .Set("description", req.Description != null ? (BsonValue)req.Description : BsonNull.Value)
                .Set("booked", ParseBool(req.Booked, false))
                .Set("pincode", req.Pincode != null ? (BsonValue)req.Pincode : BsonNull.Value)
                .Set("state", req.State != null ? (BsonValue)req.State : BsonNull.Value)
                .Set("city", req.City != null ? (BsonValue)req.City : BsonNull.Value)
                .Set("street", req.Street != null ? (BsonValue)req.Street : BsonNull.Value)
                .Set("landmark", req.Landmark != null ? (BsonValue)req.Landmark : BsonNull.Value)
                .Set("totalRooms", req.TotalRooms != null ? (BsonValue)req.TotalRooms : BsonNull.Value)
                .Set("legalDocuments", req.LegalDocuments != null ? (BsonValue)req.LegalDocuments : BsonNull.Value)
                .Set("RentPrice", req.RentPrice != null ? (BsonValue)req.RentPrice : BsonNull.Value)
                .Set("image", req.Image != null ? (BsonValue)req.Image : BsonNull.Value);

            var options = new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            };

            var updatedHouse = await _mongoDb.RawHouses.FindOneAndUpdateAsync(BuildHouseIdFilter(id), update, options);
            if (updatedHouse is null)
            {
                return StatusCode(404, new { message = "House not found" });
            }

            return StatusCode(200, new
            {
                message = "House updated successfully",
                updatedHouse
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating House: {ex}");
            return StatusCode(500, new { message = $"update House api issue: {ex.Message}", error = ex.Message });
        }
    }
}