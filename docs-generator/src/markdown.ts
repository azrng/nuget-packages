/**
 * Markdown 渲染
 *
 * 在 docs-generator 运行阶段（Node）把类库 README.md 转成 HTML 字符串，
 * 注入 data.json 供前端展示。README 内容来自仓库自身源码目录，可信。
 *
 * 仍对 <script> 块做兜底剔除，避免后续若引入外部内容时的脚本注入风险。
 */

import * as path from 'path';
import { marked } from 'marked';

/** README 相对链接改写为仓库直链所需的上下文 */
export interface RepoLinkContext {
  /** 仓库地址（不含结尾斜杠），如 https://github.com/azrng/nuget-packages */
  repositoryUrl: string;
  /** 直链使用的分支 */
  branch: string;
  /** README 所在目录相对仓库根的路径（/ 分隔） */
  directory: string;
  /** 查询仓库内路径类型；路径不存在返回 undefined */
  statType: (repoRelPath: string) => 'file' | 'dir' | undefined;
  /** 链接目标不在仓库内时的回调（直链仍生成，但会 404，供调用方告警） */
  onMissing?: (repoRelPath: string, rawTarget: string) => void;
}

/** `](target)` 中 target 为相对路径：非协议、非页内锚点、非站点根绝对 */
const RELATIVE_LINK_TARGET = /\]\((?!https?:|mailto:|data:|#|\/)([^)\s]+)((?:\s+"[^"]*")?)\)/g;

/**
 * 把 Markdown 中的相对链接与图片改写为仓库 blob/tree 直链。
 *
 * 生成产物（packages/*.md、llms-full、SPA README）发布在文档站点，
 * README 里 `](LICENSE)` 这类按仓库目录书写的相对路径按站点解析必死，
 * 须在读取 README 时按其仓库语义解析为仓库直链。
 * 代码块与行内代码不参与改写，避免误伤 `dict[i](x)` 之类文本。
 */
export function rewriteRelativeLinksToRepo(md: string, ctx: RepoLinkContext): string {
  if (!md) return '';
  // 先把代码区替换为占位符，改写完成后原样还原
  const codeTokens: string[] = [];
  const guarded = md.replace(/(```[\s\S]*?(?:```|$)|~~~[\s\S]*?(?:~~~|$)|`[^`\n]*`)/g, token => {
    codeTokens.push(token);
    return `\u0000${codeTokens.length - 1}\u0000`;
  });
  const base = ctx.repositoryUrl.replace(/\/+$/, '');
  const rewritten = guarded.replace(RELATIVE_LINK_TARGET, (match, rawTarget: string, title: string) => {
    const repoPath = path.posix.normalize(`${ctx.directory}/${rawTarget}`);
    // 越过仓库根的相对路径无仓库语义可解析，保持原样
    if (repoPath === '..' || repoPath.startsWith('../')) return match;
    const type = ctx.statType(repoPath);
    // 仓库内不存在的目标仍按文件生成直链（比站点死链更接近可用），但须告警
    if (type === undefined) ctx.onMissing?.(repoPath, rawTarget);
    // 目录用 tree、文件用 blob
    const kind = type === 'dir' ? 'tree' : 'blob';
    const encodedPath = repoPath.split('/').map(encodeURIComponent).join('/');
    return `](${base}/${kind}/${ctx.branch}/${encodedPath}${title})`;
  });
  return rewritten.replace(/\u0000(\d+)\u0000/g, (_, index: string) => codeTokens[Number(index)]);
}

// 同步解析：与现有全同步流程一致，无需 await
marked.setOptions({ async: false });

/**
 * 把 Markdown 渲染为 HTML 字符串
 * @param md 原始 Markdown 文本
 * @returns HTML 字符串；输入为空时返回空字符串
 */
export function renderMarkdown(md: string): string {
  if (!md) return '';
  const html = marked.parse(md, { async: false });
  // marked.parse(..., { async: false }) 在同步模式下返回 string
  const str = typeof html === 'string' ? html : '';
  // 兜底：剔除 <script>...</script>（含大小写、跨行）
  return str.replace(/<script\b[^>]*>[\s\S]*?<\/script>/gi, '');
}
