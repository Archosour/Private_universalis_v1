using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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

            [Fact]
            public async Task WriteMultipleRecords_ShouldPreserveOrder()
            {
                string directory = Path.Combine(
                    Path.GetTempPath(), Guid.NewGuid().ToString("N"));

                Directory.CreateDirectory(directory);

                try
                {
                    Guid connectionId = Guid.NewGuid();

                    await using (var writer = new SpoolWriter(directory, 256))
                    {
                        for (ulong i = 1; i <= 10; i++)
                        {
                            await writer.AppendAsync(new SpoolRecord
                            {
                                EventId = Guid.NewGuid(),
                                ConnectionId = connectionId,
                                SequenceNumber = i,
                                ReceivedAtUtc = DateTime.UtcNow,
                                Payload = new byte[] { (byte)i }
                            });
                        }
                    }

                    string file = Directory.GetFiles(
                        directory, "*.segment").Single();

                    var reader = new SpoolReader();

                    List<SpoolRecord> records = [];

                    await foreach (var record in reader.ReadFileAsync(file))
                    {
                        records.Add(record);
                    }

                    Assert.Equal(10, records.Count);

                    for (int i = 0; i < 10; i++)
                    {
                        Assert.Equal((ulong)(i + 1), records[i].SequenceNumber);
                        Assert.Equal((byte)(i + 1), records[i].Payload[0]);
                    }
                }
                finally
                {
                    Directory.Delete(directory, recursive: true);
                }
            }

            [Fact]
            public async Task WriteLargeRecords_ShouldRotateSegments()
            {
                string directory = Path.Combine(
                    Path.GetTempPath(), Guid.NewGuid().ToString("N"));

                Directory.CreateDirectory(directory);

                try
                {
                    await using (var writer = new SpoolWriter(directory, 1))
                    {
                        for (ulong i = 1; i <= 3; i++)
                        {
                            await writer.AppendAsync(new SpoolRecord
                            {
                                EventId = Guid.NewGuid(),
                                ConnectionId = Guid.NewGuid(),
                                SequenceNumber = i,
                                ReceivedAtUtc = DateTime.UtcNow,
                                Payload = new byte[600_000]
                            });
                        }
                    }

                    string[] files = Directory.GetFiles(
                        directory, "*.segment");

                    Assert.Equal(3, files.Length);
                }
                finally
                {
                    Directory.Delete(directory, recursive: true);
                }
            }

            [Fact]
            public async Task ReadIncompleteTail_ShouldRecoverCompleteRecords()
            {
                string directory = Path.Combine(
                    Path.GetTempPath(), Guid.NewGuid().ToString("N"));

                Directory.CreateDirectory(directory);

                try
                {
                    await using (var writer = new SpoolWriter(directory, 256))
                    {
                        for (ulong i = 1; i <= 2; i++)
                        {
                            await writer.AppendAsync(new SpoolRecord
                            {
                                EventId = Guid.NewGuid(),
                                ConnectionId = Guid.NewGuid(),
                                SequenceNumber = i,
                                ReceivedAtUtc = DateTime.UtcNow,
                                Payload = new byte[] { 1, 2, 3, 4, 5 }
                            });
                        }
                    }

                    string file = Directory.GetFiles(
                        directory, "*.segment").Single();

                    // Simulate an interrupted final record by truncating
                    // the final byte from the segment.
                    using (var stream = new FileStream(
                        file, FileMode.Open, FileAccess.Write))
                    {
                        stream.SetLength(stream.Length - 1);
                    }

                    var reader = new SpoolReader();

                    List<SpoolRecord> records = [];

                    await foreach (var record in reader.ReadFileAsync(
                        file, allowIncompleteTail: true))
                    {
                        records.Add(record);
                    }

                    Assert.Single(records);
                    Assert.Equal(1UL, records[0].SequenceNumber);
                }
                finally
                {
                    Directory.Delete(directory, recursive: true);
                }
            }

            [Fact]
            public void CalculateChecksum_ShouldMatchKnownCrc32Value()
            {
                byte[] data = System.Text.Encoding.ASCII.GetBytes("123456789");

                uint checksum = SpoolChecksum.Calculate(data);

                Assert.Equal(0xCBF43926u, checksum);
            }

            [Fact]
            public async Task ReadCorruptedPayload_ShouldThrowInvalidDataException()
            {
                string directory = Path.Combine(
                    Path.GetTempPath(), Guid.NewGuid().ToString("N"));

                Directory.CreateDirectory(directory);

                try
                {
                    await using (var writer = new SpoolWriter(directory, 256))
                    {
                        await writer.AppendAsync(new SpoolRecord
                        {
                            EventId = Guid.NewGuid(),
                            ConnectionId = Guid.NewGuid(),
                            SequenceNumber = 1,
                            ReceivedAtUtc = DateTime.UtcNow,
                            Payload = new byte[] { 10, 20, 30, 40, 50 }
                        });
                    }

                    string file = Directory.GetFiles(
                        directory, "*.segment").Single();

                    // Header is 62 bytes. Corrupt the first payload byte.
                    using (var stream = new FileStream(
                        file, FileMode.Open, FileAccess.ReadWrite))
                    {
                        stream.Position = 62;
                        int original = stream.ReadByte();

                        stream.Position = 62;
                        stream.WriteByte((byte)(original ^ 0xFF));
                    }

                    var reader = new SpoolReader();

                    await Assert.ThrowsAsync<InvalidDataException>(
                        async () =>
                        {
                            await foreach (var record in reader.ReadFileAsync(file))
                            {
                                // Reading should fail before yielding the corrupted record.
                            }
                        });
                }
                finally
                {
                    Directory.Delete(directory, recursive: true);
                }
            }

            [Fact]
            public async Task RecoverDirectory_ShouldPreserveCompleteRecordsAndRemoveIncompleteTail()
            {
                string directory = Path.Combine(
                    Path.GetTempPath(), Guid.NewGuid().ToString("N"));

                Directory.CreateDirectory(directory);

                try
                {
                    string openFile = Path.Combine(directory, "interrupted.open");

                    await using (var writer = new SpoolWriter(directory, 256))
                    {
                        await writer.AppendAsync(new SpoolRecord
                        {
                            EventId = Guid.NewGuid(),
                            ConnectionId = Guid.NewGuid(),
                            SequenceNumber = 1,
                            ReceivedAtUtc = DateTime.UtcNow,
                            Payload = [10, 20, 30]
                        });
                    }

                    string completedFile = Directory
                        .GetFiles(directory, "*.segment")
                        .Single();

                    File.Move(completedFile, openFile);

                    // Simulate a crash during the next record.
                    await using (var stream = new FileStream(
                        openFile, FileMode.Append, FileAccess.Write))
                    {
                        await stream.WriteAsync(new byte[] { 1, 2, 3, 4, 5 });
                    }

                    var recovery = new SpoolRecovery(
                        NullLogger<SpoolRecovery>.Instance);

                    IReadOnlyList<SpoolRecoveryResult> results =
                        await recovery.RecoverDirectoryAsync(directory);

                    Assert.Single(results);

                    Assert.Equal(1, results[0].RecordsRecovered);
                    Assert.True(results[0].IncompleteTailRemoved);
                    Assert.Equal(5, results[0].BytesRemoved);

                    Assert.Single(Directory.GetFiles(directory, "*.segment"));
                    Assert.Empty(Directory.GetFiles(directory, "*.open"));

                    var reader = new SpoolReader();

                    int recordsRead = 0;

                    await foreach (var record in reader.ReadFileAsync(
                        results[0].FilePath))
                    {
                        recordsRead++;
                        Assert.Equal(new byte[] { 10, 20, 30 }, record.Payload);
                    }

                    Assert.Equal(1, recordsRead);
                }
                finally
                {
                    Directory.Delete(directory, recursive: true);
                }
            }

            [Fact]
            public async Task RecoverDirectory_ShouldRejectCorruptedPayload()
            {
                string directory = Path.Combine(
                    Path.GetTempPath(), Guid.NewGuid().ToString("N"));

                Directory.CreateDirectory(directory);

                try
                {
                    await using (var writer = new SpoolWriter(directory, 256))
                    {
                        await writer.AppendAsync(new SpoolRecord
                        {
                            EventId = Guid.NewGuid(),
                            ConnectionId = Guid.NewGuid(),
                            SequenceNumber = 1,
                            ReceivedAtUtc = DateTime.UtcNow,
                            Payload = [10, 20, 30, 40]
                        });
                    }

                    string segmentFile = Directory
                        .GetFiles(directory, "*.segment")
                        .Single();

                    string openFile = Path.ChangeExtension(segmentFile, ".open");
                    File.Move(segmentFile, openFile);

                    // Corrupt the first payload byte.
                    using (var stream = new FileStream(
                        openFile, FileMode.Open, FileAccess.ReadWrite))
                    {
                        stream.Position = 62;

                        int original = stream.ReadByte();

                        stream.Position = 62;
                        stream.WriteByte((byte)(original ^ 0xFF));
                    }

                    var recovery = new SpoolRecovery(
                        NullLogger<SpoolRecovery>.Instance);

                    await Assert.ThrowsAsync<InvalidDataException>(
                        async () => await recovery.RecoverDirectoryAsync(directory));

                    // Corrupted data must remain available for investigation.
                    Assert.True(File.Exists(openFile));
                    Assert.Empty(Directory.GetFiles(directory, "*.segment"));
                }
                finally
                {
                    Directory.Delete(directory, recursive: true);
                }
            }

        }
    }
}
