// Controllers/BookingsController.cs

using System.Globalization;
using backend_dotnet9.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend_dotnet9.Controllers;

[ApiController]
[Route("api/booking")]
public class BookingsController : ControllerBase
{
    private readonly MongoDbService _mongoDb;
    private readonly string _uploadsRoot;

    public BookingsController(MongoDbService mongoDb, IWebHostEnvironment env)
    {
        _mongoDb = mongoDb;
        _uploadsRoot = Path.Combine(env.ContentRootPath, "uploads");
        Directory.CreateDirectory(_uploadsRoot);
    }

    public sealed class CreateBookingRequest
    {
        public string? OwnerId { get; set; }
        public string? OwnerFullname { get; set; }
        public string? OwnerEmail { get; set; }
        public string? TenantId { get; set; }
        public string? TenantFullname { get; set; }
        public string? TenantEmail { get; set; }
        public string? HouseId { get; set; }
        public string? HouseCode { get; set; }
        public string? State { get; set; }
        public string? City { get; set; }
        public string? Street { get; set; }
        public string? Image { get; set; }
        public object? RentPrice { get; set; }
    }

    public sealed class BookingFormRequest
    {
        public string? NamePlan { get; set; }
        public string? Description { get; set; }
        public string? TrialDays { get; set; }
        public string? Features { get; set; }
        public string? TimeDays { get; set; }
        public string? Cost { get; set; }
        public string? Code { get; set; }
        public string? Status { get; set; }
        public object? RentPrice { get; set; }
        public object? OwnerChecked { get; set; }
        public string? ApprovalStatus { get; set; }
        public string? MaintenaceRequest { get; set; }
        public string? MaintenaceRequestStatus { get; set; }
        public IFormFile? File { get; set; }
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

        var fileName = $"booking-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(_uploadsRoot, fileName);

        await using var stream = new FileStream(fullPath, FileMode.Create);
        await file.CopyToAsync(stream);

        return Path.Combine("uploads", fileName).Replace("\\", "/");
    }

    private static BsonValue ParseBsonIdOrString(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return BsonNull.Value;
        }

        return ObjectId.TryParse(value, out var oid) ? (BsonValue)oid : (BsonValue)value;
    }

    private static FilterDefinition<BsonDocument> BuildBookingIdFilter(string id)
    {
        var builder = Builders<BsonDocument>.Filter;
        return ObjectId.TryParse(id, out var oid)
            ? builder.Eq("_id", oid)
            : builder.Eq("_id", id);
    }

    private static FilterDefinition<BsonDocument> BuildFieldIdOrStringFilter(string fieldName, string value)
    {
        var builder = Builders<BsonDocument>.Filter;
        var values = new List<BsonValue> { value };
        if (ObjectId.TryParse(value, out var oid))
        {
            values.Add(oid);
        }

        return builder.In(fieldName, values);
    }

    private static double ParseMonthlyPrice(object? rawPrice)
    {
        if (rawPrice is null)
        {
            return 0;
        }

        if (rawPrice is System.Text.Json.JsonElement elem)
        {
            if (elem.ValueKind == System.Text.Json.JsonValueKind.Number && elem.TryGetDouble(out var num))
            {
                return num;
            }
            if (elem.ValueKind == System.Text.Json.JsonValueKind.String &&
                double.TryParse(elem.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedStr))
            {
                return parsedStr;
            }
            return 0;
        }

        if (rawPrice is double d) return d;
        if (rawPrice is int i) return i;
        if (rawPrice is long l) return l;
        if (rawPrice is decimal dec) return (double)dec;

        return double.TryParse(rawPrice.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0;
    }

    private static bool ParseBool(object? raw, bool defaultValue = false)
    {
        if (raw is null)
        {
            return defaultValue;
        }

        if (raw is System.Text.Json.JsonElement elem)
        {
            return elem.ValueKind switch
            {
                System.Text.Json.JsonValueKind.True => true,
                System.Text.Json.JsonValueKind.False => false,
                System.Text.Json.JsonValueKind.String => elem.GetString()?.Trim().ToLowerInvariant() is "true" or "1" or "yes",
                _ => defaultValue
            };
        }

        if (raw is bool b) return b;
        return raw.ToString()?.Trim().ToLowerInvariant() is "true" or "1" or "yes";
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

    // POST /api/booking/createbooking
    [HttpPost("createbooking")]
    public async Task<IActionResult> PostCreateBooking([FromBody] CreateBookingRequest req)
    {
        try
        {
            Console.WriteLine($"Estoy en BookingController - line 10 - req.body.houseId:  {req.HouseId}");

            var now = DateTime.UtcNow;
            var bookingDoc = new BsonDocument
            {
                ["ownerId"] = ParseBsonIdOrString(req.OwnerId),
                ["ownerfullname"] = req.OwnerFullname != null ? (BsonValue)req.OwnerFullname : BsonNull.Value,
                ["owneremail"] = req.OwnerEmail != null ? (BsonValue)req.OwnerEmail : BsonNull.Value,
                ["tenantId"] = ParseBsonIdOrString(req.TenantId),
                ["tenantfullname"] = req.TenantFullname != null ? (BsonValue)req.TenantFullname : BsonNull.Value,
                ["tenantemail"] = req.TenantEmail != null ? (BsonValue)req.TenantEmail : BsonNull.Value,
                ["houseId"] = ParseBsonIdOrString(req.HouseId),
                ["houseCode"] = req.HouseCode != null ? (BsonValue)req.HouseCode : BsonNull.Value,
                ["state"] = req.State != null ? (BsonValue)req.State : BsonNull.Value,
                ["city"] = req.City != null ? (BsonValue)req.City : BsonNull.Value,
                ["street"] = req.Street != null ? (BsonValue)req.Street : BsonNull.Value,
                ["image"] = req.Image != null ? (BsonValue)req.Image : BsonNull.Value,
                ["bookedAt"] = now,
                ["ownerChecked"] = false,
                ["approvalStatus"] = "notApplied",
                ["leftdays"] = 0,
                ["ContractInitDay"] = now,
                ["notification"] = string.Empty,
                ["RentPrice"] = req.RentPrice != null
                    ? BsonValue.Create(ParseMonthlyPrice(req.RentPrice))
                    : BsonNull.Value,
                ["contract"] = false,
                ["maintenaceRequest"] = string.Empty,
                ["maintenaceRequestStatus"] = "None",
                ["lastPaymentDate"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

            await _mongoDb.RawBookings.InsertOneAsync(bookingDoc);

            return StatusCode(200, new
            {
                newBooking = SerializeDoc(bookingDoc),
                message = "Booking Created Successfully .."
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = $"create booking api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/booking/listAllBookingsDocuments
    [HttpGet("listAllBookingsDocuments")]
    public async Task<IActionResult> GetListAllBookings()
    {
        try
        {
            var bookings = await _mongoDb.RawBookings
                .Find(Builders<BsonDocument>.Filter.Empty)
                .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
                .Limit(12)
                .ToListAsync();

            return StatusCode(200, new
            {
                success = true,
                data = bookings.Select(SerializeDoc).ToList()
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new { message = $"get all Bookings api issue : {ex.Message}", error = ex.Message });
        }
    }

    // DELETE /api/booking/delete-Booking/{id}
    [HttpDelete("delete-Booking/{id}")]
    public async Task<IActionResult> DeleteBooking(string id)
    {
        try
        {
            await _mongoDb.RawBookings.FindOneAndDeleteAsync(BuildBookingIdFilter(id));
            return StatusCode(200, new { message = "Booking Deleted Successfully" });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(200, new { message = $"delete Booking api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/booking/update-Booking/{id}
    [HttpPut("update-Booking/{id}")]
    public async Task<IActionResult> PutUpdateBooking(string id, [FromForm] BookingFormRequest req, IFormFile? image)
    {
        try
        {
            var uploaded = image ?? req.File;
            var imagePath = await SaveUploadedFileAsync(uploaded);

            var update = Builders<BsonDocument>.Update
                .Set("nameplan", req.NamePlan != null ? (BsonValue)req.NamePlan : BsonNull.Value)
                .Set("description", req.Description != null ? (BsonValue)req.Description : BsonNull.Value)
                .Set("trialdays", req.TrialDays != null ? (BsonValue)req.TrialDays : BsonNull.Value)
                .Set("features", req.Features != null ? (BsonValue)req.Features : BsonNull.Value)
                .Set("timedays", req.TimeDays != null ? (BsonValue)req.TimeDays : BsonNull.Value)
                .Set("cost", req.Cost != null ? (BsonValue)req.Cost : BsonNull.Value)
                .Set("code", req.Code != null ? (BsonValue)req.Code : BsonNull.Value)
                .Set("status", req.Status != null ? (BsonValue)req.Status : BsonNull.Value)
                .Set("createdAt", DateTime.UtcNow);

            if (!string.IsNullOrWhiteSpace(imagePath))
            {
                update = update.Set("image", imagePath);
            }

            var options = new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            };

            var updatedBooking = await _mongoDb.RawBookings.FindOneAndUpdateAsync(BuildBookingIdFilter(id), update, options);
            if (updatedBooking is not null)
            {
                return StatusCode(200, new
                {
                    message = "Booking updated successfully",
                    updatedBooking = SerializeDoc(updatedBooking)
                });
            }

            Console.WriteLine("Booking not found");
            return StatusCode(200, new { message = "Booking Not updated successfully" });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating Booking: {ex}");
            return StatusCode(500, new { message = $"update Booking api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/booking/get-single-Booking/{id}
    [HttpGet("get-single-Booking/{id}")]
    public async Task<IActionResult> GetSingleBooking(string id)
    {
        try
        {
            var booking = await _mongoDb.RawBookings
                .Find(BuildBookingIdFilter(id))
                .FirstOrDefaultAsync();

            Console.WriteLine($"Estoy en GetSingleBookingCrtl - line 139 - Booking: {booking}");
            return StatusCode(200, new
            {
                message = "Single Booking Fetched Successfully",
                Booking = booking is not null ? SerializeDoc(booking) : null
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(500, new { message = $"get single Booking api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/booking/listAllBookingsByTenantId/{tenantId}
    [HttpGet("listAllBookingsByTenantId/{tenantId}")]
    public async Task<IActionResult> GetListAllBookingsByTenantId(string tenantId)
    {
        Console.WriteLine($"Estoy en BookingController -GetListAllBookingsByTenantId- line 130 - GetListAllBookingsByTenantId: {tenantId}");
        try
        {
            var bookings = await _mongoDb.RawBookings
                .Find(BuildFieldIdOrStringFilter("tenantId", tenantId))
                .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
                .Limit(12)
                .ToListAsync();

            var serialized = bookings.Select(SerializeDoc).ToList();
            if (serialized.Count == 0)
            {
                return StatusCode(404, new
                {
                    message = "No bookings found for this tenant",
                    total = 0,
                    Bookings = Array.Empty<object>()
                });
            }

            return StatusCode(200, new
            {
                message = "All Bookings fetched successfully",
                total = serialized.Count,
                Bookings = serialized
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return StatusCode(500, new { message = $"get all Bookings api issue : {ex.Message}", error = ex.Message });
        }
    }

    // GET /api/booking/listAllBookingsByOwnerId/{ownerId}
            
    [HttpGet("listAllBookingsByOwnerId/{ownerId}")]
    public async Task<IActionResult> GetListAllBookingsByOwnerId(string ownerId)
    {
        Console.WriteLine($"Im at booking controller- GetListAllHousesByOwnerBtrue - line 401 - req.body.ownerId:  {ownerId}");
        try
        {
            Console.WriteLine($"Im at booking controller - GetListAllHousesByOwnerId- line 404 - req.body.ownerId:  {ownerId}");
            if (string.IsNullOrWhiteSpace(ownerId))
            {
                return BadRequest(new { message = "ownerId is required to fetch houses by owner" });
            }

            var ownerBookings = await _mongoDb.RawBookings
                .Find(BuildFieldIdOrStringFilter("ownerId", ownerId))
                .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
                .Limit(12)
                .ToListAsync();

            var serialized = ownerBookings.Select(SerializeDoc).ToList();
            Console.WriteLine($"Im at booking controller - GetListAllHousesByOwnerId - line 416 - houses:  {serialized.Count}");

            return Ok(new
            {
                message = "Houses fetched successfully for owner",
                total = serialized.Count,
                ownerbooking = serialized
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error fetching houses by owner: {ex}");
            return StatusCode(500, new { message = "Failed to fetch houses for owner", error = ex.Message });
        }
    }

    // PUT /api/booking/updateBookinghousechecked/{id}
    [HttpPut("updateBookinghousechecked/{id}")]
    public async Task<IActionResult> PutUpdateBookingHouseChecked(string id, [FromForm] BookingFormRequest req)
    {
        try
        {
            var monthlyPrice = ParseMonthlyPrice(req.RentPrice);
            Console.WriteLine($"Estoy en BookingController - line 203 - PutUpdateBookingHouseCheckedCtrl - monthlyPrice: {monthlyPrice}");

            
;           var today = DateTime.Today;
            var currentDay = today.Day;
            var currentYear = today.Year;
            var currentMonth = today.Month;

            var totalDaysInMonth = DateTime.DaysInMonth(currentYear, currentMonth);
            var dailyRate = totalDaysInMonth > 0 ? monthlyPrice / totalDaysInMonth : 0;
            var daysLeftInMonth = (totalDaysInMonth - currentDay) + 1;
            var initialAmountToPay = Math.Round(dailyRate * daysLeftInMonth, 2);

            Console.WriteLine($"Estoy en HouseController - line 464 - PutUpdateBookingHouseCheckedCtrl - req.params.id: {id}");
            Console.WriteLine($"Estoy en HouseController - line 465 - PutUpdateBookingHouseCheckedCtrl - req.OwnerChecked: {req.OwnerChecked}");

            var update = Builders<BsonDocument>.Update
                .Set("ownerChecked", "true")
                .Set("approvalStatus", req.ApprovalStatus != null ? (BsonValue)req.ApprovalStatus : BsonNull.Value)
                .Set("leftdays", daysLeftInMonth)
                .Set("initialAmountToPay", initialAmountToPay)
                .Set("initialAmountToPayStatus", "Not Paid")
                .Set("contract", true);

            var options = new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            };

            var updated = await _mongoDb.RawBookings.FindOneAndUpdateAsync(BuildBookingIdFilter(id), update, options);
            if (updated is not null)
            {
                return StatusCode(200, new
                {
                    message = "Booking updated successfully",
                    updatedHousebookedownerChecked = SerializeDoc(updated)
                });
            }

            Console.WriteLine("House not found");
            return StatusCode(401, new { message = "Booking Not updated successfully" });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating House: {ex}");
            return StatusCode(500, new { message = $"update Booking house checked api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/booking/bookinghousecreatemaintreq/{id}
    [HttpPut("bookinghousecreatemaintreq/{id}")]
    public async Task<IActionResult> PutBookingHouseCreateMaintReq(string id, [FromForm] BookingFormRequest req)
    {
        try
        {
            var update = Builders<BsonDocument>.Update
                .Set("maintenaceRequest", req.MaintenaceRequest != null ? (BsonValue)req.MaintenaceRequest : BsonNull.Value);

            var options = new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            };

            var updated = await _mongoDb.RawBookings.FindOneAndUpdateAsync(BuildBookingIdFilter(id), update, options);
            if (updated is not null)
            {
                Console.WriteLine($"House updated successfully - line 280 - PutbookinghousecreatemaintreqCtrl: {updated}");
                return StatusCode(200, new
                {
                    message = "Booking updated successfully",
                    maintenaceRequestUpdated = SerializeDoc(updated)
                });
            }

            Console.WriteLine("House not found");
            return StatusCode(401, new { message = "Booking Not updated successfully" });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating House: {ex}");
            return StatusCode(500, new { message = $"create maintenance request api issue : {ex.Message}", error = ex.Message });
        }
    }

    // PUT /api/booking/bookingupdatemaintreq/{id}
    [HttpPut("bookingupdatemaintreq/{id}")]
    public async Task<IActionResult> PutBookingUpdateMaintReq(string id, [FromForm] BookingFormRequest req)
    {
        try
        {
            Console.WriteLine($"Estoy en HouseController - line 334 - PutbookingupdatemaintreqCtrl - Booking Id - req.params.id: {id}");

            var update = Builders<BsonDocument>.Update
                .Set("maintenaceRequest", req.MaintenaceRequest != null ? (BsonValue)req.MaintenaceRequest : BsonNull.Value)
                .Set("maintenaceRequestStatus", req.MaintenaceRequestStatus != null ? (BsonValue)req.MaintenaceRequestStatus : BsonNull.Value);

            var options = new FindOneAndUpdateOptions<BsonDocument>
            {
                ReturnDocument = ReturnDocument.After
            };

            var updated = await _mongoDb.RawBookings.FindOneAndUpdateAsync(BuildBookingIdFilter(id), update, options);
            if (updated is not null)
            {
                Console.WriteLine($"Booking Document updated successfully: {updated}");
                return StatusCode(200, new
                {
                    message = "Booking updated successfully",
                    maintenaceRequestUpdated = SerializeDoc(updated)
                });
            }

            Console.WriteLine("House not found");
            return StatusCode(401, new { message = "Booking Not updated successfully" });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error updating Booking: {ex}");
            return StatusCode(500, new { message = $"update maintenance request api issue : {ex.Message}", error = ex.Message });
        }
    }
}