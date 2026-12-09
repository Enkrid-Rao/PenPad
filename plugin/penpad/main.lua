--[[ ------------------------------------------------------------------
  PenPad · Xournal++ 1.3.8 插件
  ------------------------------------------------------------------
  设计：外部小工具（PenPad.exe）只负责「把命令写进 command.txt，
  再模拟一次 Ctrl+Alt+F13」。插件每次被这个加速键唤醒时读取命令、
  执行、写回 state.ini。这样：
    - 驱动只需要一个按键（F13 / Ctrl+Alt+F13）；
    - 新增功能只改小工具和本文件，不用改驱动；
    - 插件内部没有定时器/文件监听，完全由按键驱动。

  重要限制（v1.3.8 实测）：
    - 只使用新式 kebab-case action：changeActionState / activateAction /
      getActionState；不要再使用 app.uiAction 的 ACTION_* 名字。
    - getActionState 只能用于「有状态」的 action（select-tool、tool-size、
      tool-color、tool-pen-line-style、layer-active、zoom 等），
      对 undo/save/goto-next 调用可能崩。
    - 颜色写入只传 0xRRGGBB；changeToolColor 会自动保留 alpha。
    - tool-size 只能是 0..4。
    - initUi 里只能 registerUi / getFolder / 读文件，不能碰文档或 UI。
    - Windows 版 print 不可见，所以自己写 penpad.log。
  ------------------------------------------------------------------ ]]

local M = {
  lastSeq = -1,
  lastSig = "",
  presets = {},
  currentPreset = 0,
  pen = nil,          -- 最近一支笔 {tool=..., color=..., size=..., style=..., label=...}
  lastTool = nil,
  activeLabel = "",   -- 当前预设/工具的可读名称
  drawType = "",      -- 当前启用的绘图类型（drawLine 等），普通笔为空
}

-- Xournal++ 的「绘图类型」是独立的布尔 action（不是 ToolType）：
-- 选中画笔后再把它打开，画笔就会画直线 / 矩形 / 椭圆 / 箭头 / 曲线。
local DRAW_ACTIONS = {
  drawLine = "tool-draw-line",
  drawRect = "tool-draw-rectangle",
  drawEllipse = "tool-draw-ellipse",
  drawArrow = "tool-draw-arrow",
  drawDoubleArrow = "tool-draw-double-arrow",
  drawSpline = "tool-draw-spline",
}

local function joinPath(dir, name)
  if not dir or dir == "" then return name end
  local sep = package.config:sub(1, 1)
  if dir:sub(-1) == "\\" or dir:sub(-1) == "/" then return dir .. name end
  return dir .. sep .. name
end

-- 路径：优先用 Xournal++ 的官方目录；取不到再退回本机已知路径。
local function getFolderSafe(kind)
  local ok, p = pcall(app.getFolder, kind)
  if ok and type(p) == "string" and p ~= "" then return p end
  local base = os.getenv("LOCALAPPDATA") or ""
  if kind == "config" then return joinPath(base, "xournalpp\\plugin-settings\\penpad") end
  return joinPath(base, "xournalpp\\plugin-state\\penpad")
end

local CONFIG_DIR = getFolderSafe("config")
local STATE_DIR = getFolderSafe("state")
local LOG_PATH = joinPath(CONFIG_DIR, "penpad.log")
local CMD_PATH = joinPath(STATE_DIR, "command.txt")
local STATE_PATH = joinPath(STATE_DIR, "state.ini")

local function log(fmt, ...)
  local ok, msg = pcall(string.format, fmt, ...)
  if not ok then msg = tostring(fmt) end
  local f = io.open(LOG_PATH, "a")
  if not f then return end
  f:write(os.date("%Y-%m-%d %H:%M:%S"), "  ", msg, "\n")
  f:close()
end

local function safe(name, fn, ...)
  local ok, err = pcall(fn, ...)
  if not ok then log("[ERROR] %s: %s", name, tostring(err)) end
  return ok, err
end

local function trim(s)
  return (s:gsub("^%s+", ""):gsub("%s+$", ""))
end

local function readText(path)
  local f = io.open(path, "r")
  if not f then return nil end
  local s = f:read("*a")
  f:close()
  if s and s:sub(1, 3) == "\239\187\191" then s = s:sub(4) end
  return s
end

-- state.ini 是「小文件、单次读」，直接覆盖写比 remove+rename 稳：
-- remove+rename 在 Windows 上会和正在读它的 PenPad 抢锁（remove 成功、rename 失败时
-- 状态文件会直接消失），HUD 就只能拿到旧状态。
-- 另外把 seq 放在最后一行：读到半截文件时 seq 不匹配，PenPad 会等下一次重试，而不是用脏数据。
local function writeStateFile(path, text)
  local f = io.open(path, "w")
  if not f then return false end
  local ok = f:write(text)
  f:close()
  return ok ~= nil
end

-- 读 command.txt：key=value / # 注释 / 空行
local function readCommand()
  local text = readText(CMD_PATH)
  if not text then return nil end
  local t = {}
  for rawLine in text:gmatch("[^\r\n]+") do
    local line = trim(rawLine)
    if line ~= "" and line:sub(1, 1) ~= "#" then
      local k, v = line:match("^([%w_%-]+)%s*=%s*(.-)$")
      if k then t[k:lower()] = v end
    end
  end
  return t
end

local function readStateFile()
  local text = readText(STATE_PATH)
  if not text then return {} end
  local t = {}
  for line in text:gmatch("[^\r\n]+") do
    local k, v = trim(line):match("^([%w_%-]+)%s*=%s*(.-)$")
    if k then t[k:lower()] = v end
  end
  return t
end

local function currentTool()
  local ok, v = pcall(app.getActionState, "select-tool")
  if ok and type(v) == "number" then return v end
  return app.C.Tool_none
end

local function currentColor()
  local ok, info = pcall(app.getToolInfo, "active")
  if ok and type(info) == "table" and type(info.color) == "number" then
    return info.color % 0x1000000
  end
  local ok2, raw = pcall(app.getActionState, "tool-color")
  if ok2 and type(raw) == "number" then return raw % 0x1000000 end
  return nil
end

local function currentSize()
  local ok, v = pcall(app.getActionState, "tool-size")
  return ok and type(v) == "number" and v or nil
end

local function currentStyle()
  local ok, v = pcall(app.getActionState, "tool-pen-line-style")
  if ok and type(v) == "string" and v ~= "" and v ~= "none" then return v end
  return nil
end

-- 当前启用的绘图类型；没有就是 ""（普通画笔）。
local function currentDrawType()
  for name, action in pairs(DRAW_ACTIONS) do
    local ok, v = pcall(app.getActionState, action)
    if ok and v == true then return name end
  end
  return ""
end

local function toolName(t)
  local C = app.C
  if t == C.Tool_pen then return "pen" end
  if t == C.Tool_eraser then return "eraser" end
  if t == C.Tool_highlighter then return "highlighter" end
  if t == C.Tool_text then return "text" end
  if t == C.Tool_hand then return "hand" end
  if t == C.Tool_selectRegion then return "selectRegion" end
  if t == C.Tool_selectRect then return "selectRect" end
  if t == C.Tool_selectObject then return "selectObject" end
  if t == C.Tool_laserPointerPen then return "laserPointerPen" end
  if t == C.Tool_laserPointerHighlighter then return "laserPointerHighlighter" end
  if t == C.Tool_verticalSpace then return "verticalSpace" end
  return "none"
end

local function isPenLike(t)
  return t == app.C.Tool_pen or t == app.C.Tool_highlighter
      or t == app.C.Tool_laserPointerPen or t == app.C.Tool_laserPointerHighlighter
end

local function sizeConst(name)
  if type(name) == "number" then
    if name >= 0 and name <= 4 then return name end
    return nil
  end
  if type(name) ~= "string" or name == "" then return nil end
  local v = app.C["ToolSize_" .. name]
  if type(v) == "number" and v >= 0 and v <= 4 then return v end
  return nil
end

local function sizeName(v)
  local names = { "veryThin", "thin", "medium", "thick", "veryThick" }
  return names[v + 1] or "medium"
end

local function toolConst(name)
  if DRAW_ACTIONS[name] then return app.C.Tool_pen end
  local map = {
    pen = "Tool_pen",
    eraser = "Tool_eraser",
    highlighter = "Tool_highlighter",
    text = "Tool_text",
    hand = "Tool_hand",
    selectRegion = "Tool_selectRegion",
    selectRect = "Tool_selectRect",
    selectObject = "Tool_selectObject",
    laser = "Tool_laserPointerPen",
    laserPointerPen = "Tool_laserPointerPen",
    laserPointerHighlighter = "Tool_laserPointerHighlighter",
    verticalSpace = "Tool_verticalSpace",
  }
  local key = map[name] or ("Tool_" .. tostring(name))
  return app.C[key]
end

local function rememberPen()
  local t = currentTool()
  if not isPenLike(t) then return end
  M.pen = {
    tool = t,
    color = currentColor(),
    size = currentSize(),
    style = currentStyle(),
    label = (M.activeLabel ~= "" and M.activeLabel) or toolName(t),
  }
end

local function applyPen(p)
  if not p or type(p.tool) ~= "number" then return false end
  pcall(app.changeActionState, "select-tool", p.tool)
  if p.color then
    pcall(app.changeToolColor, { color = p.color, tool = toolName(p.tool) })
  end
  if p.size and p.size >= 0 and p.size <= 4 then
    pcall(app.changeActionState, "tool-size", p.size)
  end
  if p.tool == app.C.Tool_pen and p.style and p.style ~= "" and p.style ~= "none" then
    pcall(app.changeActionState, "tool-pen-line-style", p.style)
  end
  M.lastTool = p.tool
  return true
end

local function restorePen()
  if M.pen then
    applyPen(M.pen)
    M.activeLabel = M.pen.label or ""
  else
    pcall(app.changeActionState, "select-tool", app.C.Tool_pen)
    M.activeLabel = ""
  end
end

local function applyPreset(cmd)
  local requested = cmd.tool or "pen"
  local drawAction = DRAW_ACTIONS[requested]
  local t = toolConst(requested) or app.C.Tool_pen
  pcall(app.changeActionState, "select-tool", t)

  if cmd.color and cmd.color ~= "" and
     (t == app.C.Tool_pen or t == app.C.Tool_highlighter or t == app.C.Tool_text) then
    local hex = cmd.color:gsub("[^%x]", "")
    if #hex == 6 then
      local c = tonumber(hex, 16)
      local ok, err = pcall(app.changeToolColor, { color = c, tool = toolName(t) })
      if not ok then log("[WARN] color: %s", tostring(err)) end
    end
  end

  local sz = sizeConst(cmd.size or "medium")
  if sz then pcall(app.changeActionState, "tool-size", sz) end

  if t == app.C.Tool_pen then
    local style = cmd.style or "plain"
    pcall(app.changeActionState, "tool-pen-line-style", style)
  end

  -- 绘图类型：预设要画「横虚线」时打开 tool-draw-line；普通笔预设则关掉上一次的绘图类型。
  local prevDraw = currentDrawType()
  if drawAction then
    if prevDraw ~= requested then pcall(app.changeActionState, drawAction, true) end
    M.drawType = requested
  elseif prevDraw ~= "" then
    pcall(app.changeActionState, DRAW_ACTIONS[prevDraw], false)
    M.drawType = ""
  end

  M.lastTool = t
  M.activeLabel = cmd.label or toolName(t)
  if isPenLike(t) then
    M.pen = { tool = t, color = currentColor(), size = currentSize(),
              style = currentStyle(), label = M.activeLabel }
  end
  M.currentPreset = tonumber(cmd.preset or "") or 0
  log("[INFO] apply preset=%s tool=%s size=%s color=%s label=%s draw=%s",
      tostring(cmd.preset), toolName(t), tostring(cmd.size), tostring(cmd.color), tostring(cmd.label),
      tostring(M.drawType))
  return true
end

local function toggleEraser()
  if currentTool() == app.C.Tool_eraser then
    restorePen()
  else
    rememberPen()
    pcall(app.changeActionState, "select-tool", app.C.Tool_eraser)
  end
end

local function toggleHand()
  if currentTool() == app.C.Tool_hand then
    restorePen()
  else
    rememberPen()
    pcall(app.changeActionState, "select-tool", app.C.Tool_hand)
  end
end

local function toggleLasso()
  if currentTool() == app.C.Tool_selectRegion then
    restorePen()
  else
    rememberPen()
    pcall(app.changeActionState, "select-tool", app.C.Tool_selectRegion)
  end
end

local function setToolByName(name)
  local t = toolConst(name)
  if not t then return false end
  if isPenLike(t) then rememberPen() end
  pcall(app.changeActionState, "select-tool", t)
  M.lastTool = t
  return true
end

local function sizeStep(delta)
  local t = currentTool()
  if t ~= app.C.Tool_pen and t ~= app.C.Tool_highlighter and t ~= app.C.Tool_eraser then
    return
  end
  local sz = currentSize()
  if not sz then return end
  local n = math.max(0, math.min(4, sz + delta))
  pcall(app.changeActionState, "tool-size", n)
  M.lastTool = t
  -- 记住调整后的粗细：橡皮/手型切走再回来时，恢复的是「调过的那支笔」，而不是预设里的原值。
  if M.pen and (t == app.C.Tool_pen or t == app.C.Tool_highlighter) then
    M.pen.size = n
    M.pen.tool = t
  end
end

local function page(direction)
  if direction == "next" then pcall(app.activateAction, "goto-next")
  elseif direction == "prev" then pcall(app.activateAction, "goto-previous")
  elseif direction == "first" then pcall(app.activateAction, "goto-first")
  elseif direction == "last" then pcall(app.activateAction, "goto-last")
  elseif tonumber(direction) then
    local n = tonumber(direction)
    local ok, st = pcall(app.getDocumentStructure)
    if ok and st and st.pages and #st.pages > 0 then
      n = math.max(1, math.min(#st.pages, n))
      pcall(app.setCurrentPage, n)
    end
  end
end

local function zoom(kind)
  if kind == "in" then
    local z = app.getZoom() * 1.2
    pcall(app.changeActionState, "zoom", math.min(z, 8.0))
  elseif kind == "out" then
    local z = app.getZoom() / 1.2
    pcall(app.changeActionState, "zoom", math.max(z, 0.1))
  elseif kind == "fit" then pcall(app.activateAction, "zoom-fit")
  elseif kind == "100" then pcall(app.activateAction, "zoom-100")
  elseif tonumber(kind) then
    pcall(app.changeActionState, "zoom", math.max(0.1, math.min(8.0, tonumber(kind))))
  end
end

local function writeState(seq)
  local t = currentTool()
  local color = currentColor()
  local size = currentSize()
  local style = currentStyle()
  local lines = {
    "ts=" .. tostring(os.time()),
    "tool=" .. toolName(t),
    "color=" .. (color and string.format("%06x", color) or ""),
    "size=" .. (size and sizeName(size) or ""),
    "size_value=" .. tostring(size or ""),
    "style=" .. tostring(style or ""),
    "draw=" .. currentDrawType(),
    "preset=" .. tostring(M.currentPreset or 0),
    "label=" .. ((M.activeLabel ~= "" and M.activeLabel) or (M.pen and M.pen.label) or toolName(t)),
  }
  if M.pen then
    lines[#lines + 1] = "pen_tool=" .. toolName(M.pen.tool)
    lines[#lines + 1] = "pen_color=" .. (M.pen.color and string.format("%06x", M.pen.color) or "")
    lines[#lines + 1] = "pen_size=" .. (M.pen.size and sizeName(M.pen.size) or "")
    lines[#lines + 1] = "pen_style=" .. tostring(M.pen.style or "")
    lines[#lines + 1] = "pen_label=" .. tostring(M.pen.label or "")
  end
  lines[#lines + 1] = "seq=" .. tostring(seq or "")
  writeStateFile(STATE_PATH, table.concat(lines, "\n") .. "\n")
end

local function dispatch()
  local cmd = readCommand()
  if not cmd then log("[WARN] 没有 command.txt"); return end
  local seq = tonumber(cmd.seq or "") or -1
  local sig = table.concat({ cmd.cmd or "", cmd.arg or "", cmd.preset or "",
                             cmd.tool or "", cmd.size or "", cmd.color or "" }, "|")
  if seq >= 0 and seq == M.lastSeq then return end
  if seq < 0 and sig == M.lastSig then return end
  M.lastSeq = seq
  M.lastSig = sig

  local c = (cmd.cmd or ""):lower()
  if c == "apply" then
    applyPreset(cmd)
  elseif c == "toggle" then
    local a = (cmd.arg or ""):lower()
    if a == "eraser" then toggleEraser()
    elseif a == "hand" then toggleHand()
    elseif a == "lasso" or a == "selectregion" then toggleLasso()
    else log("[WARN] toggle %s 未知", tostring(a)) end
  elseif c == "tool" then
    setToolByName(cmd.arg or cmd.tool or "pen")
  elseif c == "size_up" then
    sizeStep(1)
  elseif c == "size_down" then
    sizeStep(-1)
  elseif c == "undo" then
    pcall(app.activateAction, "undo")
  elseif c == "redo" then
    pcall(app.activateAction, "redo")
  elseif c == "save" then
    pcall(app.activateAction, "save")
  elseif c == "page" then
    page(cmd.arg or "next")
  elseif c == "zoom" then
    zoom(cmd.arg or "in")
  elseif c == "layer" then
    local a = (cmd.arg or ""):lower()
    if a == "next" then pcall(app.activateAction, "layer-goto-next")
    elseif a == "prev" then pcall(app.activateAction, "layer-goto-previous")
    elseif a == "new" then pcall(app.activateAction, "layer-new-above-current")
    elseif a == "delete" then pcall(app.activateAction, "layer-delete")
    else log("[WARN] layer %s 未知", tostring(a)) end
  elseif c == "fullscreen" then
    pcall(app.activateAction, "fullscreen")
  elseif c == "new_page" then
    pcall(app.activateAction, "new-page-after")
  elseif c == "delete_page" then
    pcall(app.activateAction, "delete-page")
  elseif c == "sync" or c == "noop" then
    -- 只同步状态
  else
    log("[WARN] 未知命令: %s %s", tostring(cmd.cmd), tostring(cmd.arg))
  end

  writeState(seq)
end

-- 全局函数名（registerUi 的 callback 按名字查找，不能是 local）
function penpadDispatch()
  safe("dispatch", dispatch)
end

function penpadSync()
  safe("sync", function()
    local t = currentTool()
    if isPenLike(t) then rememberPen() end
    writeState(tonumber(M.lastSeq or -1))
  end)
end

function initUi()
  -- 只注册；绝不在这里执行任何会改文档/UI 的 action。
  local cfgDir = CONFIG_DIR
  log("initUi: config=%s state=%s", tostring(cfgDir), tostring(STATE_DIR))

  -- 单命令入口：外部小工具写 command.txt 后模拟这个组合键。
  app.registerUi({
    menu = "PenPad · 执行命令",
    callback = "penpadDispatch",
    accelerator = "<Control><Alt>F13",
  })

  -- 手动同步/诊断入口（菜单里可点，不影响键盘）。
  app.registerUi({
    menu = "PenPad · 同步状态",
    callback = "penpadSync",
  })

  pcall(app.registerPlaceholder, "mode", "笔盘状态")
  pcall(app.setPlaceholderValue, "mode", "PenPad 就绪")
end
