# 介面專注 | Interface Focus

**正式發布版 / Release: 1.0.0**  
適用遊戲版本 / Game version: 1.0.0

## 功能 | Features

### 繁體中文

開啟王爾德升級介面或意見箱時，暫時隱藏已開啟的可移動機器／容器視窗，並記錄其位置。關閉目標介面後，重新顯示原先開啟的機器視窗並還原位置。

電話會在開啟目標介面時關閉。只有電話原先已開啟，且關閉的是意見箱時，才會重新開啟電話；關閉王爾德升級介面後，電話保持關閉。

王爾德升級介面會先完成建立並呈現一個畫面週期，之後才處理機器視窗，以減少介面出現前的同步卡頓。期間機器視窗可能短暫與升級介面同時顯示。

無需設定。模組不加入置頂、鎖定或閒置輪詢功能。

**注意：** 本模組針對遊戲原版內建的機器介面設計。其他模組新增的介面可能無法識別，因此不保證能套用隱藏與位置恢復功能。

### English

When the Wilde upgrade UI or Feedback UI opens, the mod temporarily hides open movable machine/container windows and records their positions. When the target UI closes, it shows the machine windows that were open before and restores their positions.

The phone is closed when either target UI opens. It is reopened only if it was already open and the Feedback UI closes. After the Wilde upgrade UI closes, the phone stays closed.

The Wilde upgrade UI is created and allowed one frame to render before machine windows are handled. This moves the synchronous window work out of the UI's initial opening path. Machine windows may briefly overlap the upgrade UI during that frame.

No configuration is required. The mod does not add bring-to-front, window locks, or idle polling.

**Note:** This mod is designed for the game's built-in machine interfaces. Interfaces added by other mods may not be recognized, so the hide and position-restore features may not apply to them.

## 開發參考 | Development References

- [Close All Windows mod](https://steamcommunity.com/sharedfiles/filedetails/?id=3829075091) — window closing behavior reference; not a dependency.
- [Close All Windows source](https://github.com/dbfoxtw/probably-stolen-mods/tree/main/mods/close-all-windows) — source reference; not a dependency.
- [Layout Memory mod](https://steamcommunity.com/sharedfiles/filedetails/?id=3835141019) — window-position memory reference; not a dependency.

## AI 開發揭露 | AI Development Notice

本模組程式與說明由 AI 輔助撰寫及除錯；作者已在遊戲內進行功能與暴力測試。AI 產生的程式仍可能有錯誤，請透過工作坊留言回報問題。  
The code and documentation were developed and debugged with AI assistance. The author performed in-game functional and stress testing. AI-assisted code may still contain errors; please report issues in the Workshop comments.

## 建置 | Build

以 PowerShell 執行 `build.ps1`。預設使用 Steam 常見安裝路徑；若遊戲裝在其他位置，可指定遊戲資料夾：

```powershell
./build.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Probably Stolen'
```

建置輸出會寫入 `release/`。
