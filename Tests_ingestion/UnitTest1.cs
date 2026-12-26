using MongoDB.Bson;
using Private_Universalis_v2_Ingestion.Models;
using Private_Universalis_v2_Ingestion.Spooling;

namespace Tests_ingestion
{
    public class UnitTest1
    {
        public sealed class SpoolWriterTests
        {
            [Fact]
            public async Task WriteAndRead_ShouldPreserveOriginalPayload()
            {
                // Arrange
                string directory = Path.Combine(
                    Path.GetTempPath(),
                    "UniversalisTests",
                    Guid.NewGuid().ToString("N"));

                Directory.CreateDirectory(directory);

                byte[] originalPayload = new BsonDocument
        {
            { "event", "listings/add" },
            { "item", 46185 },
            { "world", 91 },
            {
                "listings",
                new BsonArray
                {
                    new BsonDocument
                    {
                        { "pricePerUnit", 12500 },
                        { "quantity", 3 },
                        { "listingID", "test-listing-001" }
                    }
                }
            }
        }.ToBson();

                var originalRecord = new SpoolRecord
                {
                    EventId = Guid.NewGuid(),
                    ConnectionId = Guid.NewGuid(),
                    SequenceNumber = 1,
                    ReceivedAtUtc = DateTime.UtcNow,
                    Payload = originalPayload
                };

                // Act
                await using (var writer = new SpoolWriter(directory, 256))
                {
                    await writer.AppendAsync(originalRecord);
                }

                string[] files = Directory.GetFiles(
                    directory, "*.segment");

                Assert.Single(files);

                var reader = new SpoolReader();

                List<SpoolRecord> recoveredRecords = [];

                await foreach (var record in reader.ReadFileAsync(files[0]))
                {
                    recoveredRecords.Add(record);
                }

                // Assert
                Assert.Single(recoveredRecords);

                SpoolRecord recovered = recoveredRecords[0];

                Assert.Equal(originalRecord.EventId, recovered.EventId);
                Assert.Equal(originalRecord.ConnectionId, recovered.ConnectionId);
                Assert.Equal(originalRecord.SequenceNumber, recovered.SequenceNumber);
                Assert.Equal(originalRecord.ReceivedAtUtc, recovered.ReceivedAtUtc);

                Assert.Equal(originalPayload, recovered.Payload);

                // Cleanup
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
