namespace StockHistoryImporter.Python;

using global::Python.Runtime;

internal static class TextFromImageReader
{
    public static string ReadTextFromImage(byte[] imageBytes) // using python and easyocr
    {
        // It needs python to be initilized. PythonEngine.Initialize(); PythonEngine.BeginAllowThreads();
        var result = "";
        using (Py.GIL())
        {
            dynamic np = Py.Import("numpy");
            dynamic cv2 = Py.Import("cv2");
            dynamic easyocr = Py.Import("easyocr");

            dynamic nparr = np.frombuffer(imageBytes, np.uint8);
            dynamic img = cv2.imdecode(nparr, cv2.IMREAD_COLOR);
            dynamic gray = cv2.cvtColor(img, cv2.COLOR_BGR2GRAY);
            dynamic thresh = cv2.adaptiveThreshold(gray, 255, cv2.ADAPTIVE_THRESH_GAUSSIAN_C, cv2.THRESH_BINARY_INV, 11, 2);
            int height = gray.shape[0].As<int>();
            int width = gray.shape[1].As<int>();
            // Require lines to span most of the image so tall glyphs survive.
            int horizontalLength = Math.Max(15, width * 2 / 3) | 1;
            int verticalLength = Math.Max(15, height * 2 / 3) | 1;
            dynamic horizontalKernel = np.ones(new int[] { 1, horizontalLength }, np.uint8);
            dynamic verticalKernel = np.ones(new int[] { verticalLength, 1 }, np.uint8);
            // Bridge gaps only while detecting lines. Subtract the mask from the original threshold.
            dynamic horizontalGapKernel = np.ones(new int[] { 1, 7 }, np.uint8);
            dynamic verticalGapKernel = np.ones(new int[] { 7, 1 }, np.uint8);
            dynamic horizontalCandidates = cv2.morphologyEx(thresh, cv2.MORPH_CLOSE, horizontalGapKernel);
            dynamic verticalCandidates = cv2.morphologyEx(thresh, cv2.MORPH_CLOSE, verticalGapKernel);
            dynamic horizontalLines = cv2.morphologyEx(horizontalCandidates, cv2.MORPH_OPEN, horizontalKernel);
            dynamic verticalLines = cv2.morphologyEx(verticalCandidates, cv2.MORPH_OPEN, verticalKernel);
            dynamic grid = cv2.bitwise_or(horizontalLines, verticalLines);
            dynamic textMask = cv2.subtract(thresh, grid);

            // Reconnect character strokes cut where they crossed the grid.
            dynamic repairKernel = np.ones(new int[] { 5, 5 }, np.uint8);
            dynamic repaired = cv2.morphologyEx(textMask, cv2.MORPH_CLOSE, repairKernel);
            dynamic clean = cv2.bitwise_and(repaired, thresh);
            
            cv2.imwrite("preprocessed.png", clean); // Optionally persist this preprocessed image for inspection
            Console.WriteLine("Preprocessed image saved as 'preprocessed.png' for inspection under path {0}.", Directory.GetCurrentDirectory());

            dynamic reader = easyocr.Reader(new string[] { "en" }, gpu: false);
            dynamic ocrResults = reader.readtext(clean);
            foreach (dynamic item in ocrResults)
            {
                // item structure: [bbox, text, confidence]
                string raw = item[1]?.ToString() ?? string.Empty;
                _ = !float.TryParse(item[2]?.ToString(), out float confidence);
                string normalized = raw.Replace(" ", "").Replace("$", "S").Replace(">", "7").Replace("^", "1");
                Console.WriteLine($"RAW: '{raw}' CONF: {confidence}");
                result += normalized;
                if (result.Length == 5) result = result[1..]; // it has a border on the left and top sides, and it is reading it as a letter very often
                if (result.Length >= 4) break;
            }
        }

        return result;
    }
}
