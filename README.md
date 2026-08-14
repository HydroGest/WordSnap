# WordSnap

WordSnap 是一个基于 Avalonia 的桌面英语词句采集与学习工具。它把“看到句子 -> 选中单词/词组 -> 保存上下文 -> LLM 生成词条资料 -> 复习/导出”放在一个完整流程里。

## 功能

- 全局热键唤起录入窗口
- 原句自动分词与词块选择
- 记录原句上下文和可选来源
- 自动生成释义、词性、例句、搭配和助记
- 词库搜索、筛选、重新生成和删除
- 导出 Markdown，可直接作为 Obsidian vault 使用
- 支持 OpenAI 兼容接口，也支持无 API Key 的本地接口

## 使用流程

1. 启动后应用驻留系统托盘。
2. 按 `Ctrl+Shift+Space` 唤起录入窗口。
3. 粘贴或输入原句，点击单词或词组进行选择。
4. 可选填写来源，然后点击“保存记录”。
5. 保存后自动加入生成队列，可在“单词本”查看生成状态。
6. 在“设置”中配置 LLM 服务。

## 构建运行

需要 .NET 8 SDK。

```bash
dotnet restore
dotnet build
dotnet run
```

## 设置

在应用内“设置”页配置：

- Base URL
- API Key
- 模型名称
- 请求超时
- 并发生成数量

配置保存在 `%APPDATA%\WordSnap\settings.json`。

## 数据

词库数据保存在 `%APPDATA%\WordSnap\wordbook.json`。

## 导出

在“单词本”页点击“导出 Markdown”，默认导出到 `文档\WordSnapExport`。导出目录包含 `README.md` 和每个词条的 Markdown 文件。

## 技术栈

- Avalonia UI
- .NET 8
- OpenAI 兼容 Chat Completions API
