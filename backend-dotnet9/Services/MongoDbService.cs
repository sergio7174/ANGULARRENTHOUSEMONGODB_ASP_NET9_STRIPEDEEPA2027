// Services/MongoDbService.cs
using backend_dotnet9.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend_dotnet9.Services;

public class MongoDbService(IMongoDatabase database)
{
    private readonly IMongoDatabase _database = database;

    public IMongoCollection<User> Users => _database.GetCollection<User>("users");
    public IMongoCollection<House> Houses => _database.GetCollection<House>("Houses");
    public IMongoCollection<Booking> Bookings => _database.GetCollection<Booking>("bookingDetails");
    public IMongoCollection<BsonDocument> RawBookings => _database.GetCollection<BsonDocument>("bookingDetails");
    public IMongoCollection<BsonDocument> RawHouses => _database.GetCollection<BsonDocument>("Houses");
    public IMongoCollection<BsonDocument> RawUsers => _database.GetCollection<BsonDocument>("users");

    public static bool TryParseObjectId(string? value, out ObjectId objectId)
    {
        objectId = ObjectId.Empty;
        return !string.IsNullOrWhiteSpace(value) && ObjectId.TryParse(value, out objectId);
    }

    public static FilterDefinition<T> BuildIdOrFieldFilter<T>(string fieldName, string rawValue)
    {
        var builder = Builders<T>.Filter;
        var filters = new List<FilterDefinition<T>>
        {
            builder.Eq(fieldName, (BsonValue)rawValue)
        };

        if (ObjectId.TryParse(rawValue, out var oid))
        {
            filters.Add(builder.Eq(fieldName, (BsonValue)oid));
        }

        return builder.Or(filters);
    }
}