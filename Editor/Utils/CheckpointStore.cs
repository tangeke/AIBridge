using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

namespace AIBridge.Editor
{
    internal static class CheckpointStore
    {
        [Serializable]
        internal sealed class CheckpointMetadata
        {
            public string checkpointId;
            public string scope;
            public string targetPath;
            public string targetName;
            public string checkpointName;
            public string message;
            public string createdAtUtc;
            public string snapshotRelativePath;
            public string contentHash;
            public long sizeBytes;
        }

        [Serializable]
        internal sealed class CheckpointDiffResult
        {
            public string checkpointId;
            public string targetPath;
            public string leftHash;
            public string rightHash;
            public bool changed;
            public string leftSource;
            public string rightSource;
        }

        private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        private static string RootDirectory => Path.Combine(ProjectRoot ?? string.Empty, "AIBridgeCache", "checkpoints");

        internal static CheckpointMetadata Create(string scope, string targetPath, string checkpointName, string message)
        {
            EnsureTargetExists(targetPath);

            var checkpointId = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}";
            var scopeDir = GetScopeTargetDirectory(scope, targetPath);
            var checkpointDir = Path.Combine(scopeDir, checkpointId);
            Directory.CreateDirectory(checkpointDir);

            var snapshotFileName = "snapshot" + Path.GetExtension(targetPath);
            var snapshotPath = Path.Combine(checkpointDir, snapshotFileName);
            File.Copy(targetPath, snapshotPath, true);

            var metadata = new CheckpointMetadata
            {
                checkpointId = checkpointId,
                scope = scope,
                targetPath = NormalizePath(targetPath),
                targetName = Path.GetFileNameWithoutExtension(targetPath),
                checkpointName = string.IsNullOrWhiteSpace(checkpointName) ? Path.GetFileNameWithoutExtension(targetPath) : checkpointName,
                message = message,
                createdAtUtc = DateTime.UtcNow.ToString("O"),
                snapshotRelativePath = snapshotFileName,
                contentHash = ComputeFileHash(snapshotPath),
                sizeBytes = new FileInfo(snapshotPath).Length
            };

            WriteMetadata(checkpointDir, metadata);
            return metadata;
        }

        internal static List<CheckpointMetadata> List(string scope, string targetPath)
        {
            var scopeDir = GetScopeTargetDirectory(scope, targetPath);
            if (!Directory.Exists(scopeDir))
            {
                return new List<CheckpointMetadata>();
            }

            return Directory.GetDirectories(scopeDir)
                .Select(ReadMetadata)
                .Where(metadata => metadata != null)
                .OrderByDescending(metadata => metadata.createdAtUtc, StringComparer.Ordinal)
                .ToList();
        }

        internal static CheckpointMetadata Find(string scope, string targetPath, string checkpointId)
        {
            return List(scope, targetPath).FirstOrDefault(item => string.Equals(item.checkpointId, checkpointId, StringComparison.OrdinalIgnoreCase));
        }

        internal static CheckpointDiffResult DiffAgainstCurrent(string scope, string targetPath, string checkpointId)
        {
            EnsureTargetExists(targetPath);
            var metadata = Find(scope, targetPath, checkpointId);
            if (metadata == null)
            {
                throw new FileNotFoundException($"Checkpoint not found: {checkpointId}");
            }

            return new CheckpointDiffResult
            {
                checkpointId = checkpointId,
                targetPath = NormalizePath(targetPath),
                leftHash = metadata.contentHash,
                rightHash = ComputeFileHash(targetPath),
                changed = !string.Equals(metadata.contentHash, ComputeFileHash(targetPath), StringComparison.OrdinalIgnoreCase),
                leftSource = "checkpoint",
                rightSource = "current"
            };
        }

        internal static CheckpointDiffResult DiffCheckpoints(string scope, string targetPath, string leftCheckpointId, string rightCheckpointId)
        {
            var left = Find(scope, targetPath, leftCheckpointId);
            var right = Find(scope, targetPath, rightCheckpointId);
            if (left == null)
            {
                throw new FileNotFoundException($"Checkpoint not found: {leftCheckpointId}");
            }
            if (right == null)
            {
                throw new FileNotFoundException($"Checkpoint not found: {rightCheckpointId}");
            }

            return new CheckpointDiffResult
            {
                checkpointId = leftCheckpointId,
                targetPath = NormalizePath(targetPath),
                leftHash = left.contentHash,
                rightHash = right.contentHash,
                changed = !string.Equals(left.contentHash, right.contentHash, StringComparison.OrdinalIgnoreCase),
                leftSource = leftCheckpointId,
                rightSource = rightCheckpointId
            };
        }

        internal static CheckpointMetadata Restore(string scope, string targetPath, string checkpointId, bool dryRun)
        {
            EnsureTargetExists(targetPath);
            var metadata = Find(scope, targetPath, checkpointId);
            if (metadata == null)
            {
                throw new FileNotFoundException($"Checkpoint not found: {checkpointId}");
            }

            if (!dryRun)
            {
                var checkpointDir = Path.Combine(GetScopeTargetDirectory(scope, targetPath), checkpointId);
                var snapshotPath = Path.Combine(checkpointDir, metadata.snapshotRelativePath);
                File.Copy(snapshotPath, targetPath, true);
            }

            return metadata;
        }

        private static string GetScopeTargetDirectory(string scope, string targetPath)
        {
            var normalizedTargetPath = NormalizePath(targetPath);
            var safeTargetName = normalizedTargetPath.Replace(':', '_').Replace('\\', '_').Replace('/', '_');
            return Path.Combine(RootDirectory, scope, safeTargetName);
        }

        private static string NormalizePath(string targetPath)
        {
            return targetPath.Replace('\\', '/');
        }

        private static void WriteMetadata(string checkpointDir, CheckpointMetadata metadata)
        {
            Directory.CreateDirectory(checkpointDir);
            var path = Path.Combine(checkpointDir, "metadata.json");
            File.WriteAllText(path, JsonConvert.SerializeObject(metadata, Formatting.Indented), Encoding.UTF8);
        }

        private static CheckpointMetadata ReadMetadata(string checkpointDir)
        {
            var path = Path.Combine(checkpointDir, "metadata.json");
            return File.Exists(path)
                ? JsonConvert.DeserializeObject<CheckpointMetadata>(File.ReadAllText(path, Encoding.UTF8))
                : null;
        }

        private static string ComputeFileHash(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha256 = SHA256.Create())
            {
                var hash = sha256.ComputeHash(stream);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        private static void EnsureTargetExists(string targetPath)
        {
            if (string.IsNullOrWhiteSpace(targetPath) || !File.Exists(targetPath))
            {
                throw new FileNotFoundException($"Checkpoint target not found: {targetPath}");
            }
        }
    }
}
