// Controllers/PaymentsController.cs

using System.Globalization;
using backend_dotnet9.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using Stripe;
using Stripe.Checkout;

namespace backend_dotnet9.Controllers;

[ApiController]
[Route("api/payments")]
public class PaymentsController : ControllerBase
{
    private readonly MongoDbService _mongoDb;
    private readonly string? _stripeSecretKey;
    private readonly string _clientUrl;

    public PaymentsController(MongoDbService mongoDb, IConfiguration configuration)
    {
        _mongoDb = mongoDb;
        _stripeSecretKey = Environment.GetEnvironmentVariable("STRIPE_SECRET_KEY")
            ?? configuration["StripeSettings:SecretKey"];
        _clientUrl = Environment.GetEnvironmentVariable("CLIENT_URL")
            ?? configuration["StripeSettings:ClientUrl"]
            ?? "http://localhost:4200";
    }

    public sealed class CreateCheckoutSessionRequest
    {
        public string? BookingId { get; set; }
    }

    private static List<BsonValue> BuildIdCandidates(string rawValue)
    {
        var values = new List<BsonValue> { rawValue };
        if (ObjectId.TryParse(rawValue, out var oid))
        {
            values.Add(oid);
        }
        return values;
    }

    private static double ParseDoubleValue(BsonValue? val)
    {
        if (val is null || val.IsBsonNull)
        {
            return 0;
        }

        return val.BsonType switch
        {
            BsonType.Int32 => val.AsInt32,
            BsonType.Int64 => val.AsInt64,
            BsonType.Double => val.AsDouble,
            BsonType.Decimal128 => (double)val.ToDecimal(),
            BsonType.String => double.TryParse(
                val.AsString,
                NumberStyles.Any,
                CultureInfo.InvariantCulture,
                out var parsed
            ) ? parsed : 0,
            _ => 0
        };
    }

    private static string? GetStringOrObjectId(BsonDocument doc, string fieldName)
    {
        if (!doc.TryGetValue(fieldName, out var val) || val.IsBsonNull)
        {
            return null;
        }

        return val.BsonType == BsonType.ObjectId ? val.AsObjectId.ToString() : val.ToString();
    }

    // POST /api/payments/create-checkout-session
    [HttpPost("create-checkout-session")]
    public async Task<IActionResult> CreateCheckoutSession([FromBody] CreateCheckoutSessionRequest request)
    {
        Console.WriteLine("Im at index.js router - line 29 - router.post - '/create-checkout-session'");
        Console.WriteLine($"Im at index.js router - line 30 - stripe initialized: {!string.IsNullOrWhiteSpace(_stripeSecretKey)}");

        try
        {
            if (string.IsNullOrWhiteSpace(_stripeSecretKey))
            {
                return StatusCode(500, new { message = "STRIPE_SECRET_KEY is not configured" });
            }

            var bookingId = request.BookingId;
            Console.WriteLine($"Im at index.js router - line 94 - router.post - bookingId: {bookingId}");
            if (string.IsNullOrWhiteSpace(bookingId))
            {
                return StatusCode(400, new { message = "bookingId is required" });
            }

            var tenantFilter = Builders<BsonDocument>.Filter.In("tenantId", BuildIdCandidates(bookingId));
            var bookings = await _mongoDb.RawBookings
                .Find(tenantFilter)
                .Sort(Builders<BsonDocument>.Sort.Descending("bookedAt"))
                .ToListAsync();

            if (bookings.Count == 0 && ObjectId.TryParse(bookingId, out var bookingOid))
            {
                var byId = await _mongoDb.RawBookings
                    .Find(Builders<BsonDocument>.Filter.Eq("_id", bookingOid))
                    .FirstOrDefaultAsync();
                if (byId is not null)
                {
                    bookings.Add(byId);
                }
            }

            Console.WriteLine($"Im at index.js router - line 117 - router.post - booking: {bookings.Count}");

            if (bookings.Count == 0)
            {
                return StatusCode(404, new { message = "Booking not found" });
            }

            var targetBooking = bookings[0];
            var houseIdStr = GetStringOrObjectId(targetBooking, "houseId");
            var bookingHouseCode = GetStringOrObjectId(targetBooking, "houseCode");

            Console.WriteLine($"Im at index.js router - line 128 - houseIdStr: {houseIdStr}");
            Console.WriteLine($"Im at index.js router - line 129 - targetBooking.houseCode: {bookingHouseCode}");

            BsonDocument? house = null;
            if (!string.IsNullOrWhiteSpace(houseIdStr))
            {
                if (ObjectId.TryParse(houseIdStr, out var houseOid))
                {
                    house = await _mongoDb.RawHouses
                        .Find(Builders<BsonDocument>.Filter.Eq("_id", houseOid))
                        .FirstOrDefaultAsync();
                }

                if (house is null)
                {
                    house = await _mongoDb.RawHouses
                        .Find(Builders<BsonDocument>.Filter.In("houseId", BuildIdCandidates(houseIdStr)))
                        .FirstOrDefaultAsync();
                }
            }

            Console.WriteLine($"Im at index.js router - line 149 - router.post - house: {house}");

            var pricePerNight = house is not null ? ParseDoubleValue(house.GetValue("pricePerNight", BsonNull.Value)) : 0;
            var rentPrice = ParseDoubleValue(targetBooking.GetValue("RentPrice", BsonNull.Value));
            var initialAmount = ParseDoubleValue(targetBooking.GetValue("initialAmountToPay", BsonNull.Value));

            var nightlyRate = pricePerNight > 0
                ? pricePerNight
                : rentPrice > 0
                    ? rentPrice
                    : initialAmount > 0
                        ? initialAmount
                        : 100;

            var unitAmountCents = (long)Math.Round(nightlyRate * 100);

            var houseCode = house is not null ? GetStringOrObjectId(house, "houseCode") : null;
            Console.WriteLine($"Im at index.js router - line 166 - house?.houseCode: {houseCode}");
            Console.WriteLine($"Im at index.js router - line 167 - targetBooking.houseCode: {bookingHouseCode}");
            Console.WriteLine($"Im at index.js router - line 168 - targetBooking.houseId: {houseIdStr}");

            var label = !string.IsNullOrWhiteSpace(houseCode)
                ? houseCode
                : !string.IsNullOrWhiteSpace(bookingHouseCode)
                    ? bookingHouseCode
                    : houseIdStr ?? string.Empty;

            var bookingOidStr = targetBooking["_id"].IsObjectId
                ? targetBooking["_id"].AsObjectId.ToString()
                : targetBooking["_id"].ToString() ?? string.Empty;

            StripeConfiguration.ApiKey = _stripeSecretKey;

            var options = new SessionCreateOptions
            {
                Mode = "payment",
                LineItems = new List<SessionLineItemOptions>
                {
                    new()
                    {
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            Currency = "usd",
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = $"House Booking ({label})"
                            },
                            UnitAmount = unitAmountCents
                        },
                        Quantity = 1
                    }
                },
                Metadata = new Dictionary<string, string>
                {
                    { "bookingId", bookingOidStr }
                },
                SuccessUrl = $"{_clientUrl}/booking/success?session_id={{CHECKOUT_SESSION_ID}}",
                CancelUrl = $"{_clientUrl}/booking/cancel?booking_id={bookingOidStr}"
            };

            var service = new SessionService();
            var session = await service.CreateAsync(options);

            var nowUtc = DateTime.UtcNow;
            var update = Builders<BsonDocument>.Update
                .Set("stripeSessionId", session.Id)
                .Set("lastPaymentStatus", "Completed")
                .Set("paymentStatus", "paid")
                .Set("lastPaymentDate", nowUtc)
                .Set("paidAt", nowUtc);

            await _mongoDb.RawBookings.UpdateOneAsync(
                Builders<BsonDocument>.Filter.Eq("_id", targetBooking["_id"]),
                update
            );

            return Ok(new
            {
                url = session.Url,
                sessionId = session.Id
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Stripe checkout error: {ex}");
            return StatusCode(500, new { message = "Failed to create checkout session" });
        }
    }
}