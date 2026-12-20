using System;
using System.Collections.Generic;
using System.Linq;

namespace ZSE.Launcher.Core
{
    public readonly struct PlannedChunkDownload
    {
        public int ChunkId { get; }
        public DeltaChunkEntry Chunk { get; }

        public PlannedChunkDownload(int chunkId, DeltaChunkEntry chunk)
        {
            ChunkId = chunkId;
            Chunk = chunk;
        }
    }

    public sealed class PackRangeBatch
    {
        public DeltaPackEntry Pack { get; }
        public long StartByte { get; }
        public long EndByteInclusive { get; }
        public long LengthBytes => EndByteInclusive - StartByte + 1;
        public List<PlannedChunkDownload> Chunks { get; }

        public PackRangeBatch(DeltaPackEntry pack, long startByte, long endByteInclusive, List<PlannedChunkDownload> chunks)
        {
            Pack = pack;
            StartByte = startByte;
            EndByteInclusive = endByteInclusive;
            Chunks = chunks;
        }
    }

    /// <summary>
    /// Groups missing chunks by pack, deduplicates them, sorts by byte offset,
    /// and coalesces adjacent/nearby byte ranges (gap &lt;= maxGapBytes) into bounded HTTP Range requests.
    /// </summary>
    public static class DeltaRangePlanner
    {
        public const long DefaultMaxGapBytes = 65536;
        public const long DefaultMaxBatchBytes = 4 * 1024 * 1024;

        public static List<PackRangeBatch> BuildBatches(
            DeltaChunkIndex index,
            IEnumerable<int> missingChunkIds,
            long maxGapBytes = DefaultMaxGapBytes,
            long maxBatchBytes = DefaultMaxBatchBytes)
        {
            if (index == null) throw new ArgumentNullException(nameof(index));
            if (missingChunkIds == null) throw new ArgumentNullException(nameof(missingChunkIds));
            if (maxGapBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxGapBytes));
            if (maxBatchBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxBatchBytes));

            var packById = new Dictionary<int, DeltaPackEntry>(index.Packs.Count);
            foreach (DeltaPackEntry pack in index.Packs)
            {
                packById[pack.PackId] = pack;
            }

            // Deduplicate chunkIds and group by packId
            var uniqueIds = new HashSet<int>();
            var byPack = new Dictionary<int, List<PlannedChunkDownload>>();

            foreach (int chunkId in missingChunkIds)
            {
                if (!uniqueIds.Add(chunkId))
                {
                    continue;
                }

                if (chunkId < 0 || chunkId >= index.Chunks.Count)
                {
                    throw new ArgumentOutOfRangeException(nameof(missingChunkIds), $"ChunkId {chunkId} is out of range.");
                }

                DeltaChunkEntry entry = index.Chunks[chunkId];
                if (!byPack.TryGetValue(entry.PackId, out List<PlannedChunkDownload>? list))
                {
                    list = new List<PlannedChunkDownload>();
                    byPack[entry.PackId] = list;
                }

                list.Add(new PlannedChunkDownload(chunkId, entry));
            }

            var batches = new List<PackRangeBatch>();
            foreach (int packId in byPack.Keys.OrderBy(id => id))
            {
                DeltaPackEntry pack = packById[packId];
                List<PlannedChunkDownload> items = byPack[packId];
                items.Sort((a, b) => a.Chunk.Offset.CompareTo(b.Chunk.Offset));

                long batchStart = -1;
                long batchEndExclusive = -1;
                var currentChunks = new List<PlannedChunkDownload>();

                for (int i = 0; i < items.Count; i++)
                {
                    PlannedChunkDownload item = items[i];
                    long itemStart = item.Chunk.Offset;
                    long itemEndExclusive = itemStart + item.Chunk.CompressedSize;

                    if (currentChunks.Count == 0)
                    {
                        batchStart = itemStart;
                        batchEndExclusive = itemEndExclusive;
                        currentChunks.Add(item);
                        continue;
                    }

                    long gap = itemStart - batchEndExclusive;
                    long mergedEnd = Math.Max(batchEndExclusive, itemEndExclusive);
                    long mergedLength = mergedEnd - batchStart;

                    if (gap <= maxGapBytes && mergedLength <= maxBatchBytes)
                    {
                        batchEndExclusive = mergedEnd;
                        currentChunks.Add(item);
                    }
                    else
                    {
                        batches.Add(new PackRangeBatch(pack, batchStart, batchEndExclusive - 1, currentChunks));
                        currentChunks = new List<PlannedChunkDownload> { item };
                        batchStart = itemStart;
                        batchEndExclusive = itemEndExclusive;
                    }
                }

                if (currentChunks.Count > 0)
                {
                    batches.Add(new PackRangeBatch(pack, batchStart, batchEndExclusive - 1, currentChunks));
                }
            }

            return batches;
        }
    }
}
