using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Racing.EditorTools
{
    /// <summary>
    /// One-off: moves everything in this course folder (Racing Project, Submission, OST, car passes)
    /// into Desktop\CS 458\CS 458 Video Game. Unity must be closed for that, so this saves, writes a
    /// small PowerShell script that waits for the editor to exit, does the moves (a rename on the same
    /// drive: instant, no extra disk space) and logs the result next to the destination, then quits.
    /// </summary>
    public static class MoveProject
    {
        [MenuItem("Racing/Move Project to Desktop CS 458")]
        public static void Move()
        {
            string src = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string dst = Path.Combine(desk, "CS 458", "CS 458 Video Game");
            if (!Directory.Exists(Path.Combine(desk, "CS 458")))
            {
                EditorUtility.DisplayDialog("Move project", "Desktop\\CS 458 was not found.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Move project",
                    $"Unity will close, then everything in\n{src}\nmoves into\n{dst}\n\nReopen the project from there afterwards.",
                    "Move and close Unity", "Cancel")) return;

            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();

            int pid = Process.GetCurrentProcess().Id;
            string log = Path.Combine(desk, "CS 458", "move_log.txt");
            string ps = Path.Combine(Path.GetTempPath(), "move_samurai_sprint.ps1");
            File.WriteAllText(ps,
$@"$ErrorActionPreference = 'Continue'
$src = '{src.Replace("'", "''")}'
$dst = '{dst.Replace("'", "''")}'
$log = '{log.Replace("'", "''")}'
'start ' + (Get-Date) | Out-File $log
try {{ Wait-Process -Id {pid} -Timeout 300 -ErrorAction SilentlyContinue }} catch {{}}
# the editor's import workers / shader compilers are separate processes: wait for them too
for ($w = 0; $w -lt 60 -and (Get-Process -Name 'Unity','UnityShaderCompiler','Unity.ILPP.Runner','bee_backend' -ErrorAction SilentlyContinue); $w++) {{ Start-Sleep -Seconds 2 }}
Start-Sleep -Seconds 4
New-Item -ItemType Directory -Force -Path $dst | Out-Null
foreach ($item in Get-ChildItem -LiteralPath $src -Force) {{
  $target = Join-Path $dst $item.Name
  if (Test-Path -LiteralPath $target) {{ 'SKIP (already there): ' + $item.Name | Out-File $log -Append; continue }}
  $ok = $false
  for ($i = 0; $i -lt 40 -and -not $ok; $i++) {{
    try {{ Move-Item -LiteralPath $item.FullName -Destination $target -ErrorAction Stop; $ok = $true }}
    catch {{ Start-Sleep -Seconds 3; $err = $_.Exception.Message }}
  }}
  if ($ok) {{ 'moved: ' + $item.Name | Out-File $log -Append }} else {{ 'FAILED: ' + $item.Name + ' : ' + $err | Out-File $log -Append }}
}}
'done ' + (Get-Date) | Out-File $log -Append
");
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{ps}\"",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            EditorApplication.Exit(0);
        }
    }
}
