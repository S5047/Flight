using System.Text.Json;

// Interfaces/IFileDownloader.cs
public interface IFileDownloader
{
    Task<Stream> DownloadAsync(string filePath);
}
// Interfaces/IAirlineProcessor.cs
public interface IAirlineProcessor
{
    Task<List<FlightData>> ProcessAsync(Stream fileStream);
}
// Interfaces/IDataSaver.cs
public interface IDataSaver<T>
{
    Task SaveAsync(List<T> data);
}
// Interfaces/IAirlineProcessorFactory.cs
public interface IAirlineProcessorFactory
{
    IAirlineProcessor GetProcessor(string airlineCode);
}
// Models/FlightData.cs
public class FlightData
{
    public string FlightNumber { get; set; }
    public string Origin { get; set; }
    public string Destination { get; set; }
    public DateTime DepartureTime { get; set; }
    public DateTime ArrivalTime { get; set; }
}
// Models/EmiratesFlight.cs
public class EmiratesFlight
{
    public string Code { get; set; }
    public string From { get; set; }
    public string To { get; set; }
    public string Departure { get; set; }
    public string Arrival { get; set; }
}
// Models/LufthansaFlight.cs
public class LufthansaFlight
{
    public string FlightId { get; set; }
    public string DepartureCity { get; set; }
    public string ArrivalCity { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
}
// Helpers/CsvParser.cs
public static class CsvParser
{
    public static async Task<List<Dictionary<string, string>>> ParseAsync(Stream fileStream)
    {
        using var reader = new StreamReader(fileStream);
        var content = await reader.ReadToEndAsync();

        var lines = content.Split('\n')
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => line.Trim())
            .ToList();

        if (!lines.Any()) return new List<Dictionary<string, string>>();

        var headers = lines[0].Split(',').Select(h => h.Trim()).ToArray();
        var result = new List<Dictionary<string, string>>();

        foreach (var line in lines.Skip(1))
        {
            var values = line.Split(',');
            var dict = new Dictionary<string, string>();

            for (int i = 0; i < headers.Length && i < values.Length; i++)
            {
                dict[headers[i]] = values[i].Trim();
            }

            result.Add(dict);
        }

        return result;
    }
}
// Helpers/DictionaryExtensions.cs
public static class DictionaryExtensions
{
    public static string GetValueOrDefault(this Dictionary<string, string> dict, string key)
    {
        return dict.TryGetValue(key, out var value) ? value : null;
    }
}
// Services/AzureBlobDownloader.cs
public class AzureBlobDownloader : IFileDownloader
{
    public async Task<Stream> DownloadAsync(string filePath)
    {
        return new MemoryStream(await File.ReadAllBytesAsync(filePath));
    }
}
// Services/EmiratesProcessor.cs
public class EmiratesProcessor : IAirlineProcessor
{
    public async Task<List<FlightData>> ProcessAsync(Stream fileStream)
    {
        var rows = await CsvParser.ParseAsync(fileStream);

        return rows.Select(row => new FlightData
        {
            FlightNumber = row.GetValueOrDefault("Code"),
            Origin = row.GetValueOrDefault("From"),
            Destination = row.GetValueOrDefault("To"),
            DepartureTime = DateTime.TryParse(row.GetValueOrDefault("Departure"), out var dep) ? dep : DateTime.MinValue,
            ArrivalTime = DateTime.TryParse(row.GetValueOrDefault("Arrival"), out var arr) ? arr : DateTime.MinValue
        }).ToList();
    }
}
// Services/LufthansaProcessor.cs
public class LufthansaProcessor : IAirlineProcessor
{
    public async Task<List<FlightData>> ProcessAsync(Stream fileStream)
    {
        var rows = await CsvParser.ParseAsync(fileStream);

        return rows.Select(row => new FlightData
        {
            FlightNumber = row.GetValueOrDefault("FlightId"),
            Origin = row.GetValueOrDefault("DepartureCity"),
            Destination = row.GetValueOrDefault("ArrivalCity"),
            DepartureTime = DateTime.TryParse(row.GetValueOrDefault("Start"), out var dep) ? dep : DateTime.MinValue,
            ArrivalTime = DateTime.TryParse(row.GetValueOrDefault("End"), out var arr) ? arr : DateTime.MinValue
        }).ToList();
    }
}
// Services/JsonFlightDataSaver.cs
 

public class JsonFlightDataSaver : IDataSaver<FlightData>
{
    private readonly string _filePath;

    public JsonFlightDataSaver(string filePath)
    {
        _filePath = filePath;
    }

    public async Task SaveAsync(List<FlightData> data)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        var json = JsonSerializer.Serialize(data, options);
        await File.WriteAllTextAsync(_filePath, json);
    }
}
// Factories/AirlineProcessorFactory.cs
public class AirlineProcessorFactory : IAirlineProcessorFactory
{
    private readonly Dictionary<string, IAirlineProcessor> _processors;

    public AirlineProcessorFactory(Dictionary<string, IAirlineProcessor> processors)
    {
        _processors = processors;
    }

    public IAirlineProcessor GetProcessor(string airlineCode)
    {
        if (_processors.TryGetValue(airlineCode, out var processor))
            return processor;

        throw new ArgumentException($"No processor found for airline: {airlineCode}");
    }
}
// Jobs/JobExecutor.cs
public class JobExecutor
{
    private readonly IFileDownloader _fileDownloader;
    private readonly IAirlineProcessorFactory _processorFactory;
    private readonly IDataSaver<FlightData> _dataSaver;

    public JobExecutor(IFileDownloader fileDownloader,
                       IAirlineProcessorFactory processorFactory,
                       IDataSaver<FlightData> dataSaver)
    {
        _fileDownloader = fileDownloader;
        _processorFactory = processorFactory;
        _dataSaver = dataSaver;
    }

    public async Task RunAsync(string airlineCode, string filePath)
    {
        var stream = await _fileDownloader.DownloadAsync(filePath);
        var processor = _processorFactory.GetProcessor(airlineCode);
        var data = await processor.ProcessAsync(stream);
        await _dataSaver.SaveAsync(data);
    }
}
class Program
{
    static async Task Main(string[] args)
    {
        string airlineCode = "Emirates"; // Or "Lufthansa"
        string inputFilePath = "flightdata.csv";
        string outputFilePath = "FlightDataOutput.json";

        IFileDownloader fileDownloader = new AzureBlobDownloader();

        var processorMap = new Dictionary<string, IAirlineProcessor>
        {
            { "Emirates", new EmiratesProcessor() },
            { "Lufthansa", new LufthansaProcessor() }
        };

        IAirlineProcessorFactory processorFactory = new AirlineProcessorFactory(processorMap);
        IDataSaver<FlightData> dataSaver = new JsonFlightDataSaver(outputFilePath);

        var executor = new JobExecutor(fileDownloader, processorFactory, dataSaver);
        await executor.RunAsync(airlineCode, inputFilePath);

        Console.WriteLine($"✅ Flight data saved to {outputFilePath}");
    }
}
