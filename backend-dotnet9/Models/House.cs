// Models/House.cs

using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace backend_dotnet9.Models;

[BsonIgnoreExtraElements]
public class House
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    [JsonPropertyName("_id")]
    public string? Id { get; set; }

    [BsonElement("houseCode")]
    [JsonPropertyName("houseCode")]
    public string? HouseCode { get; set; }

    [BsonElement("title")]
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [BsonElement("description")]
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [BsonElement("ownerId")]
    [JsonPropertyName("ownerId")]
    public BsonValue? OwnerId { get; set; }

    [BsonElement("booked")]
    [JsonPropertyName("booked")]
    public BsonValue? Booked { get; set; }

    [BsonElement("RentPrice")]
    [JsonPropertyName("RentPrice")]
    public BsonValue? RentPrice { get; set; }

    [BsonElement("images")]
    [JsonPropertyName("images")]
    public List<string>? Images { get; set; }

    [BsonElement("createdAt")]
    [JsonPropertyName("createdAt")]
    public BsonValue? CreatedAt { get; set; }

    [BsonElement("updatedAt")]
    [JsonPropertyName("updatedAt")]
    public BsonValue? UpdatedAt { get; set; }
}