// Models/User.cs
using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace backend_dotnet9.Models;

[BsonIgnoreExtraElements]
public class User
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    [JsonPropertyName("_id")]
    public string? Id { get; set; }

    [BsonElement("name")]
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [BsonElement("email")]
    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [BsonElement("password")]
    [JsonIgnore]
    public string? Password { get; set; }

    [BsonElement("role")]
    [JsonPropertyName("role")]
    public string? Role { get; set; }

    [BsonElement("phone")]
    [JsonPropertyName("phone")]
    public string? Phone { get; set; }

    [BsonElement("profileImage")]
    [JsonPropertyName("profileImage")]
    public string? ProfileImage { get; set; }

    [BsonElement("createdAt")]
    [JsonPropertyName("createdAt")]
    public BsonValue? CreatedAt { get; set; }

    [BsonElement("updatedAt")]
    [JsonPropertyName("updatedAt")]
    public BsonValue? UpdatedAt { get; set; }
}