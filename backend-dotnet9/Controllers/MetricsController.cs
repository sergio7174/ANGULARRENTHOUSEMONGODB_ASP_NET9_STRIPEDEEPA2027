// Controllers/MetricsController.cs

using System.Globalization;
using backend_dotnet9.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend_dotnet9.Controllers;

[ApiController]
[Route("api/metrics")]
public class MetricsController(MongoDbService mongoDb) : ControllerBase
{
    private readonly MongoDbService _mongoDb = mongoDb;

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

    private static double ParseNumericBson(BsonValue? value)
    {
        if (value is null || value.IsBsonNull)
        {
            return 0;
        }

        return value.BsonType switch
        {
            BsonType.Int32 => value.AsInt32,
            BsonType.Int64 => value.AsInt64,
            BsonType.Double => value.AsDouble,
            BsonType.Decimal128 => (double)value.ToDecimal(),
            BsonType.String => double.TryParse(
                value.AsString,
                NumberStyles.Any,
                CultureInfo.InvariantCulture,
                out var parsed
            ) ? parsed : 0,
            _ => 0
        };
    }

    // GET /api/metrics
    [HttpGet]
    public async Task<IActionResult> GetDashboardStats()
    {
        try
        {
            var userCountsPipeline = new[]
            {
                new BsonDocument("$group", new BsonDocument
                {
                    { "_id", "$role" },
                    { "count", new BsonDocument("$sum", 1) }
                })
            };

            var userCounts = await _mongoDb.RawUsers
                .Aggregate<BsonDocument>(userCountsPipeline)
                .ToListAsync();

            int tenants = 0;
            int admins = 0;
            int owners = 0;

            foreach (var item in userCounts)
            {
                var role = item.GetValue("_id", BsonNull.Value).IsString
                    ? item["_id"].AsString
                    : string.Empty;
                // Controllers/MetricsController.cs
                var count = item.GetValue("count", new BsonInt32(0)).ToInt32();

                if (string.Equals(role, "Tenant", StringComparison.OrdinalIgnoreCase))
                {
                    tenants = count;
                }
                else if (string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
                {
                    admins = count;
                }
                else if (string.Equals(role, "Owner", StringComparison.OrdinalIgnoreCase))
                {
                    owners = count;
                }
            }

            var activeUsersCount = (int)await _mongoDb.RawUsers.CountDocumentsAsync(
                Builders<BsonDocument>.Filter.In("role", new[] { "Admin", "Owner", "Tenant" })
            );

            var activeContracts = (int)await _mongoDb.RawBookings.CountDocumentsAsync(
                Builders<BsonDocument>.Filter.Eq("contract", true)
            );

            var paidBookingsFilter = Builders<BsonDocument>.Filter.Or(
                Builders<BsonDocument>.Filter.Eq("initialAmountToPayStatus", "Paid"),
                Builders<BsonDocument>.Filter.Eq("lastPaymentStatus", "Completed")
            );

            var paidBookings = await _mongoDb.RawBookings.Find(paidBookingsFilter).ToListAsync();
            double incomingFunds = 0;
            foreach (var booking in paidBookings)
            {
                if (booking.TryGetValue("RentPrice", out var rentPriceVal))
                {
                    incomingFunds += ParseNumericBson(rentPriceVal);
                }
            }

            var maintenanceRequests = (int)await _mongoDb.RawBookings.CountDocumentsAsync(
                Builders<BsonDocument>.Filter.In("maintenaceRequestStatus", new[] { "Pending", "In Progress" })
            );

            Console.WriteLine($"Estoy en adminDashboardController - line 66 - stats.maintenanceRequests: {maintenanceRequests}");
            Console.WriteLine($"Estoy en adminDashboardController - line 67 - stats.incomingFunds: {incomingFunds}");
            Console.WriteLine($"Estoy en adminDashboardController - line 68 - stats.tenants: {tenants}");
            Console.WriteLine($"Estoy en adminDashboardController - line 69 - stats.admins: {admins}");
            Console.WriteLine($"Estoy en adminDashboardController - line 70 - stats.owners: {owners}");
            Console.WriteLine($"Estoy en adminDashboardController - line 71 - stats.activeContracts: {activeContracts}");
            Console.WriteLine($"Estoy en adminDashboardController - line 72 - stats.activeUsersCount: {activeUsersCount}");

            var stats = new
            {
                tenants,
                admins,
                owners,
                activeContracts,
                incomingFunds,
                maintenanceRequests,
                activeUsersCount
            };

            return Ok(new { success = true, data = stats });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching dashboard data",
                error = ex.Message
            });
        }
    }

    // GET /api/metrics/latest-created
    [HttpGet("latest-created")]
    public async Task<IActionResult> GetLatestCreatedHouses()
    {
        try
        {
            var latestHouses = await _mongoDb.RawHouses
                .Find(Builders<BsonDocument>.Filter.Empty)
                .Sort(Builders<BsonDocument>.Sort.Descending("createdAt"))
                .Limit(12)
                .ToListAsync();

            return Ok(new
            {
                success = true,
                data = latestHouses.Select(SerializeDoc).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching latest created houses",
                error = ex.Message
            });
        }
    }

    // GET /api/metrics/latest-booked
    [HttpGet("latest-booked")]
    public async Task<IActionResult> GetLatestBookedHouses()
    {
        try
        {
            var latestBookings = await _mongoDb.RawBookings
                .Find(Builders<BsonDocument>.Filter.Empty)
                .Sort(Builders<BsonDocument>.Sort.Descending("bookedAt"))
                .Limit(12)
                .ToListAsync();

            return Ok(new
            {
                success = true,
                data = latestBookings.Select(SerializeDoc).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching latest booked houses",
                error = ex.Message
            });
        }
    }

    // GET /api/metrics/latest-maintenance
    [HttpGet("latest-maintenance")]
    public async Task<IActionResult> GetLatestMaintenanceRequests()
    {
        Console.WriteLine("Im at admindashboardcontroller - line 128 - getLatestMaintenanceRequests ");
        try
        {
            var filter = Builders<BsonDocument>.Filter.Ne("maintenaceRequestStatus", "None");
            var latestRequests = await _mongoDb.RawBookings
                .Find(filter)
                .Sort(Builders<BsonDocument>.Sort.Descending("updatedAt"))
                .Limit(12)
                .ToListAsync();

            return Ok(new
            {
                success = true,
                data = latestRequests.Select(SerializeDoc).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching maintenance requests",
                error = ex.Message
            });
        }
    }

    // GET /api/metrics/all-maintenance-request
    [HttpGet("all-maintenance-request")]
    public async Task<IActionResult> GetAllMaintenanceRequests()
    {
        Console.WriteLine("Im at admindashboardcontroller - line 152 - getalltMaintenanceRequests ");
        try
        {
            var filter = Builders<BsonDocument>.Filter.Ne("maintenaceRequestStatus", "None");
            var allRequests = await _mongoDb.RawBookings
                .Find(filter)
                .Sort(Builders<BsonDocument>.Sort.Descending("updatedAt"))
                .ToListAsync();

            return Ok(new
            {
                success = true,
                data = allRequests.Select(SerializeDoc).ToList()
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new
            {
                success = false,
                message = "Error fetching maintenance requests",
                error = ex.Message
            });
        }
    }
}