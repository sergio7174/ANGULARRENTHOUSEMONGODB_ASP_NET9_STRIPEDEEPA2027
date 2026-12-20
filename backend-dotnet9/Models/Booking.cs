// Models/Booking
using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace backend_dotnet9.Models;

[BsonIgnoreExtraElements]
public class Booking
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    [JsonPropertyName("_id")]
    public string? Id { get; set; }

    [BsonElement("houseId")]
    [JsonPropertyName("houseId")]
    public BsonValue? HouseId { get; set; }

    [BsonElement("houseCode")]
    [JsonPropertyName("houseCode")]
    public string? HouseCode { get; set; }

    [BsonElement("tenantId")]
    [JsonPropertyName("tenantId")]
    public BsonValue? TenantId { get; set; }

    [BsonElement("ownerId")]
    [JsonPropertyName("ownerId")]
    public BsonValue? OwnerId { get; set; }

    [BsonElement("checkInDate")]
    [JsonPropertyName("checkInDate")]
    public BsonValue? CheckInDate { get; set; }

    [BsonElement("checkOutDate")]
    [JsonPropertyName("checkOutDate")]
    public BsonValue? CheckOutDate { get; set; }

    [BsonElement("status")]
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [BsonElement("RentPrice")]
    [JsonPropertyName("RentPrice")]
    public BsonValue? RentPrice { get; set; }

    [BsonElement("initialAmountToPay")]
    [JsonPropertyName("initialAmountToPay")]
    public BsonValue? InitialAmountToPay { get; set; }

    [BsonElement("stripeSessionId")]
    [JsonPropertyName("stripeSessionId")]
    public string? StripeSessionId { get; set; }

    [BsonElement("lastPaymentStatus")]
    [JsonPropertyName("lastPaymentStatus")]
    public string? LastPaymentStatus { get; set; }

    [BsonElement("paymentStatus")]
    [JsonPropertyName("paymentStatus")]
    public string? PaymentStatus { get; set; }

    [BsonElement("lastPaymentDate")]
    [JsonPropertyName("lastPaymentDate")]
    public BsonValue? LastPaymentDate { get; set; }

    [BsonElement("paidAt")]
    [JsonPropertyName("paidAt")]
    public BsonValue? PaidAt { get; set; }

    [BsonElement("bookedAt")]
    [JsonPropertyName("bookedAt")]
    public BsonValue? BookedAt { get; set; }

    [BsonElement("createdAt")]
    [JsonPropertyName("createdAt")]
    public BsonValue? CreatedAt { get; set; }
}