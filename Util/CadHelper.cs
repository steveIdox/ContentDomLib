using System;
using System.Diagnostics;
using System.IO;

namespace ContentDomLib.Util
{
    public static class CadHelper
    {
        public static string OdaFileConverterPath { get; set; } 
       
        /// <summary>
        /// Converts a DWG file into DXF (ACAD2018 format) using ODAFileConverter.
        /// Returns path to the DXF file.
        /// </summary>
        public static string DwgToDxf(string dwgPath)
        {
            if (!File.Exists(dwgPath))
                throw new FileNotFoundException($"DWG file does not exist: {dwgPath}");

            if (!File.Exists(OdaFileConverterPath))
                throw new FileNotFoundException("ODAFileConverter.exe not found: " +
                                                OdaFileConverterPath);

            // Input/output folders
            string inputDir = Path.GetDirectoryName(dwgPath)!;
            string inputFileName = Path.GetFileName(dwgPath);

            string tempDir = Path.Combine(Path.GetTempPath(),
                                          "ContentDom_DwgToDxf_" + Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(tempDir);

            // The DXF will appear in tempDir using same filename but .dxf extension
            string expectedOutputDxf = Path.Combine(tempDir,
                                                    Path.ChangeExtension(inputFileName, ".dxf"));

            // Correct ODA argument order per your screenshot:
            //  1. Input folder
            //  2. Output folder
            //  3. Output version (ACADxxxx)
            //  4. Output file type (DWG|DXF|DXB)
            //  5. Recurse (0/1)
            //  6. Audit (0/1)
            //  7. (optional) filter "*.dwg"
            string outputVersion = "ACAD2018";
            string outputType = "DXF";
            string recurse = "0";
            string audit = "0";
            string filter = "*.dwg";

            var psi = new ProcessStartInfo
            {
                FileName = OdaFileConverterPath,
                Arguments =
                    $"\"{inputDir}\" \"{tempDir}\" {outputVersion} {outputType} {recurse} {audit} \"{filter}\"",
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            string stdOut, stdErr;

            using (var proc = new Process { StartInfo = psi })
            {
                proc.Start();

                stdOut = proc.StandardOutput.ReadToEnd();
                stdErr = proc.StandardError.ReadToEnd();

                proc.WaitForExit();

                if (proc.ExitCode != 0)
                {
                    throw new Exception(
                        $"ODAFileConverter failed.\nExit code: {proc.ExitCode}\n\nSTDOUT:\n{stdOut}\n\nSTDERR:\n{stdErr}");
                }
            }

            // DXF may be written to the output directory or subfolder
            // So search for DXF(s)
            string[] dxfs = Directory.GetFiles(tempDir, "*.dxf", SearchOption.AllDirectories);

            if (dxfs.Length == 0)
            {
                throw new Exception(
                    $"ODA conversion completed but no DXF was found.\nSTDOUT:\n{stdOut}\n\nSTDERR:\n{stdErr}");
            }

            // Return the first DXF
            return dxfs[0];
        }
    }
}
