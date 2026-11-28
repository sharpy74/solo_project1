using System;
using System.IO;
using UnityEngine;

/// <summary>
/// persistentDataPath/CommandProgress/{identifier}.json 에 기록을 저장하는 진행 저장소.
/// 파일 I/O 와 저장 데이터 파손은 런타임에 실패할 수 있으므로 명시적으로 처리한다.
/// 설계 문서 13.2 에 따라 try/catch 는 이 클래스의 파일 I/O 호출에만 쓴다.
/// </summary>
public sealed class JsonFileCommandProgressStore : ICommandProgressStore
{
    private const string DIRECTORY_NAME = "CommandProgress";
    private const string TEMP_EXTENSION = ".tmp";

    private string directoryPath;

    public string DirectoryPath
    {
        get
        {
            // persistentDataPath 는 메인 스레드에서만 읽을 수 있으므로 처음 사용할 때 계산한다.
            if (directoryPath == null)
            {
                directoryPath = Path.Combine(Application.persistentDataPath, DIRECTORY_NAME);
            }
            return directoryPath;
        }
    }

    public string GetFilePath(int identifier)
    {
        return Path.Combine(DirectoryPath, identifier.ToString() + ".json");
    }

    public bool TryLoad(int identifier, out CommandProgressRecord record)
    {
        record = null;
        string path = GetFilePath(identifier);

        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            string json = File.ReadAllText(path);
            // 파손된 JSON 은 FromJson 이 예외를 던지므로 같은 블록에서 처리한다.
            record = JsonUtility.FromJson<CommandProgressRecord>(json);
        }
        catch (Exception exception)
        {
            Debug.LogError($"[CommandProgress] 진행 기록을 읽지 못해 처음부터 시작합니다. identifier: {identifier}, path: {path}\n{exception}");
            record = null;
            return false;
        }

        if (record == null || record.identifier != identifier)
        {
            Debug.LogWarning($"[CommandProgress] 진행 기록 내용이 올바르지 않아 무시합니다. identifier: {identifier}, path: {path}");
            record = null;
            return false;
        }

        return true;
    }

    public void Save(CommandProgressRecord record)
    {
        Debug.Assert(record != null);

        string path = GetFilePath(record.identifier);
        string tempPath = path + TEMP_EXTENSION;
        string json = JsonUtility.ToJson(record);

        try
        {
            Directory.CreateDirectory(DirectoryPath);

            // 임시 파일에 먼저 쓴 뒤 교체해, 쓰는 도중 종료되어도 기존 파일이 깨지지 않게 한다.
            File.WriteAllText(tempPath, json);
            if (File.Exists(path))
            {
                File.Replace(tempPath, path, null);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }
        catch (Exception exception)
        {
            Debug.LogError($"[CommandProgress] 진행 기록을 저장하지 못했습니다. identifier: {record.identifier}, path: {path}\n{exception}");
        }
    }

    public void Delete(int identifier)
    {
        string path = GetFilePath(identifier);

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception)
        {
            Debug.LogError($"[CommandProgress] 진행 기록을 삭제하지 못했습니다. identifier: {identifier}, path: {path}\n{exception}");
        }
    }
}
