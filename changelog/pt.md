# Registro de alterações

## [Unreleased]

### Novidades

- Na página **Desafios** já dá para concluir também os quatro desafios de **Sea Legends**.

### Correções

- O **Provador** não oferece mais as cinco armas e escudos de competição dos duelos, uma capa inacabada para Damiane nem o Espírito Animal, que não é equipamento.
- Na página **Casa**, os arquivos exportados de algumas casas construídas na 2.07 não podiam ser importados de novo, porque eram considerados danificados. Os arquivos já exportados agora também podem ser importados.

## [1.13.0]

### Novidades

- A nova página **Provador** em **Personagem** mostra Kliff, Oongka e Damiane em 3D com o rosto, o equipamento e as tinturas do seu save. Experimente um conjunto inteiro ou uma só peça, oculte espaços, desfaça ou refaça o que experimentou e tinja cada parte como no jogo, com material e nível de conserto. **Aplicar ao save** altera então seus itens ou cria os que faltam no inventário. A página **Tingimento** agora se chama **Compartilhar tingimento**. É preciso ter o jogo instalado.
- **Personagem → Compartilhar tingimento:** agora dá para importar tingimentos também em um save em que nada foi tingido ainda.
- Na página **Mascotes e montarias** dá para trocar ou tirar a roda, a lanterna, o compartimento de carga e o lugar do condutor de uma carroça.
- Na página **Casa** já dá para importar direto em uma casa já construída com móveis. Os móveis somem, e a confirmação informa quantos colocados a partir do inventário não voltarão como itens.

### Correções

- A janela de renomear da página **Mascotes e montarias** não fala mais em mercenário.
- A página **Loja** não mostra mais uma loja fechada como aberta. Cada loja agora aparece como aberta, fechada ou não possuída.
- Na página **Casa**, uma casa importada de um arquivo `.shimport` podia ficar com os dados de posicionamento das decorações corrompidos quando o jogo salvava de novo. Para reparar uma casa já importada, importe o mesmo arquivo outra vez.

### Outros

- O CDSE inicia e abre saves mais rápido, e a troca de abas continua ágil mesmo depois de abrir várias. O download ficou cerca de 8 MB maior.
- **Compartilhar tingimento** agora mostra o **Nível de conserto** (0–100) como no jogo, em vez de uma porcentagem de sujeira.

## [1.12.1]

Atualizado para Crimson Desert 2.07.03. Itens, móveis, conhecimentos e nomes acompanham o jogo, incluindo os móveis do Festival de Inverno, o Baú de Carga à Deriva e as Lojas do Beco dos contrabandistas, e os companheiros mostram as habilidades de trabalho adicionadas pela atualização.

### Correções

- O CDSE verifica se o jogo salvo no destino mudou antes de gravar `lobby.save`. Ao salvar no mesmo espaço, interrompe a gravação se o arquivo de lobby carregado tiver desaparecido ou se outros dados além do contador de números tiverem mudado.
- Durante a sincronização ou a busca por atualizações, os botões de configurações que não respondiam aos cliques agora ficam desativados.

### Outros

- O pacote sem atualizações online agora se chama `CDSE-<versão>-windows-x64_manual-update.zip` (antes `-noupdate`), para que o pacote padrão apareça primeiro no GitHub.

## [1.12.0]

Atualizado para Crimson Desert 2.07.01, incluindo a construção livre.

### Novidades

- **Missões principais e Missões de facção** mostram o progresso por capítulo, região e facção. Se uma missão travar, você pode redefinir um ponto de controle ou marcá-lo como concluído. Faça um backup e confira as alterações antes de prosseguir. Só o diário muda. Eventos e recompensas pulados não são ativados automaticamente.
- O novo modo **Edição além dos limites do jogo** vem desativado. Ative-o em **Configurações → Edição e limites** e escolha as opções individualmente, como recuperar missões, ultrapassar a capacidade das bolsas ou contratar mais de 100 trabalhadores convidados.
- Nas **Configurações**, escolha a tela inicial, quando fazer backups e quantos manter. Acompanhe o tema do Windows, veja uma prévia das suas cores ou use a escala de 80% ou 90% para ver mais conteúdo.

### Correções

- A **seleção de salvamento** atualiza a versão do jogo ao substituir um arquivo. Se ele mudar durante a confirmação, você precisará abri-lo novamente.

### Outros

- A troca de idioma, a abertura da janela de importação de tinturas e a importação da disposição das lojas ficaram mais rápidas.
- **SaveUltimate 1.9.0 ou anterior** exige uma única atualização manual. Feche o editor, faça uma cópia da pasta, extraia o ZIP padrão do CDSE na pasta original e execute CDSE.exe. A partir do CDSE 1.10.0, as atualizações continuam como antes.

## [1.11.3]

Atualizado para Crimson Desert 2.07.00. As listas de itens, móveis, desafios e coleção foram atualizadas para o jogo (entradas removidas saíram e 24 cercas de DLC entraram no catálogo de móveis), e a sincronização de dados do jogo lê as imagens dos companheiros de uma instalação 2.07.00.

### Correções

- **Personagem → Tingimento:** saves da versão 2.07.00 voltam a mostrar e aceitar tingimentos. A atualização renomeou um campo dos registros de tingimento, então o editor não conseguia lê-los e recusava aplicá-los.

## [1.11.2]

### Correções

- **Itens → Coleção:** o botão Carregar dados pode ser usado de novo; ele ficava desativado.
- **Itens → Inventário:** Liberar item importante não move mais itens para um inventário sem espaço; como nas outras edições, avisa que a bolsa não tem espaços livres suficientes.
- **Escolher save:** um clique duplo ou Enter pressionado não começa mais a abrir um save duas vezes, e fechar a janela enquanto o save carrega não mostra mais um erro.
- **Inicialização:** um save passado ao editor ao iniciar (por exemplo, arrastado sobre o CDSE.exe) agora também abre na primeira execução, depois da sincronização de dados do jogo oferecida; antes ficava sem abrir.
- **Todas as abas:** janelas com tabela, como Escolher save e a busca de itens, são liberadas ao fechar; o uso de memória do editor crescia a cada vez que uma era aberta.
- **Atualizar:** quando uma nova versão não inicia e o editor volta atrás, um arquivo preso por outro programa (como um antivírus) não impede mais que os outros voltem; o próprio editor podia ficar faltando.
- **Itens → Inventário, Troca de item (recompra), Personagem → Equipamento:** trocar o idioma atualiza na hora o cabeçalho da coluna Dono / Lojas em vez de manter o idioma anterior até mudar de aba.
- **Habitação → Casa:** layouts com pilares na borda da área de construção, que passam meio metro dela como no jogo, agora podem ser importados; antes eram recusados por ficar fora dessa área. Uma casa com estruturas fora do que o jogo deixa construir, ou com mais de 1.500 itens posicionados (feita com mods), agora avisa que o jogo pode ficar instável sem esse mod e é importada se você confirmar.
- **Habitação → Casa:** layouts `.shimport` com escadas sem corrimão agora podem ser importados; antes apareciam como danificados.

### Outros

- **Habitação → Casa:** a confirmação de importação ficou mais curta: primeiro o que toda importação faz e, só quando se aplica, um aviso para casas feitas com mod e as peças que ficam de fora. A nota sob as contagens da casa foi removida.
- **Todas as abas:** o editor foi otimizado; inicia, troca de aba e lê saves mais rápido.

## [1.11.1]

Atualizado para Crimson Desert 2.06.01. Agora só são testados os saves da versão do jogo verificada; saves 2.x anteriores continuam podendo ser abertos e editados.

### Outros

- **Atualizar:** a janela de atualização mostra as notas da versão com títulos, listas e negrito em vez de texto simples.

## [1.11.0]

### Novidades

- **Habitação → Catálogo de móveis:** uma nova aba lista todos os móveis do catálogo de móveis do jogo (2.06), com o custo de posicionamento em recursos do acampamento e os atributos (Atendimento, Extração de Madeira, Ferraria…). Filtre por aba, registro ou atributo e marque os móveis não registrados para registrá-los juntos. O item não é necessário.
- **Habitação → Loja:** exporte a decoração posicionada numa loja para um arquivo e importe-a na mesma loja, neste save ou em outro. Elas entram como colocadas pelo catálogo de móveis; ao recolhê-las, nenhum item é criado.
- **Habitação → Lagoa, Viveiro de Insetos:** novas abas mostram os peixes da lagoa do acampamento e os insetos do viveiro de insetos, com a ocupação de 30 e o número de Criaturas Lendárias, como no jogo. Adicione as espécies que o jogo aceita como item, até 30 e uma de cada Criatura Lendária, ou remova-as. O jogo precisa ter colocado um lá antes.
- **Mascotes e montarias:** uma espécie que você já tem pode ser adicionada de novo, exceto as que o jogo tem uma só, como os cavalos lendários Royler, Rokade e Camora, Fênix ou Navio de Comando do Oriente.
- **NPC → Mercenários:** Aplicar Visual do Equipamento dá a um mercenário corpo a corpo ou à distância o visual de qualquer elmo, armadura, luvas, calçado ou capa que ele possa usar. Um item seu é copiado como no jogo e continua seu; se você tingiu um, escolhe as cores dele ou as padrão. × tira um visual e Redefinir aparência tira todos. Homens usam roupas masculinas e mulheres, femininas; recrutas do festival não mudam de visual.
- **Escolher save:** cada save mostra a versão do jogo que o salvou por último. Verde é a versão com que esta versão do editor foi verificada; amarelo, outra versão, que pede confirmação antes de abrir; vermelho, 1.x, que não pode ser aberto.

### Correções

- **Habitação → Casa:** layouts `.shimport` com um espaço de material vazio agora podem ser importados; antes apareciam como danificados.
- **Habitação → Casa:** layouts `.shimport` importados não colocam mais papel de parede de cômodo nas paredes externas, teto sobre terraços abertos nem aberturas no piso longe das escadas.
- **Backup/Restauração:** os backups de um espaço do jogo agora ficam numa pasta `backups` comum ao lado das pastas de espaço, uma pasta por espaço; o jogo os apagava da pasta do espaço sempre que salvava ali. Os backups PRISTINE e do lobby agora também deixam uma cópia na pasta `backups/` do editor, cujas pastas agora levam o nome da conta e do espaço em vez de um hash. Backups nos lugares antigos são movidos ao abrir o save.
- **Backup/Restauração, Doutor de saves:** restaurar ou reparar não indica mais falha quando a cópia na pasta `backups/` do editor não pode ser gravada, e a restauração não deixa mais o save substituído na tela; só avisa, como ao salvar.
- **Todas as abas:** copiar chaves ou um caminho de arquivo não fecha mais o editor enquanto outro programa ocupa a área de transferência, e um erro inesperado agora mostra o código em vez de fechar o editor.
- **Itens → Inventário:** a bolsa Itens Especiais que a 2.06 criou para recompensas de DLC e Drops aparece pelo nome em vez de Armazém 4 e tem seu próprio filtro.
- **Conhecimento:** remover um conhecimento agora remove também o registro de como foi aprendido; aprendê-lo de novo registra outra vez.
- **Habitação → Casa:** as estruturas não contam mais as casas de caminho. Estruturas e objetos posicionados agora somam a Quantidade posicionada do jogo, mostrada em coluna própria, e os detalhes listam os dois por tipo.
- **Escolher save:** o menu do clique direito (Abrir save, Abrir local do arquivo, Copiar caminho do arquivo) agora é traduzido; aparecia em inglês em todos os idiomas.

### Outros

- **Habitação:** o menu Vida agora se chama Habitação; suas abas são Casa (antes Habitação), Loja (antes Negócios), Catálogo de móveis, Lagoa e Viveiro de Insetos.
- **Todas as abas:** quando algo ainda não pode ser feito, como adicionar a uma lagoa vazia, editar recordes de pesca antes da primeira captura ou adicionar um mercenário a um save sem nenhum, o motivo agora aparece em uma caixa vermelha, ou azul quando um botão do editor resolve (como ativar o terreno antes). O que bloqueia uma aba inteira aparece em uma faixa sob o cabeçalho dela.
- **Arquivos:** casas, tingimentos e decorações de loja agora são todos exportados como arquivos `.cdse`, e importar um do tipo errado informa o que o arquivo contém. Arquivos `.suhouse` e `.sudye` não são mais lidos.
- **NPC → Mercenários:** os detalhes mostram a apresentação do mercenário sob a imagem em vez da lista de nível, atributos e habilidades.
- **NPC → Mercenários:** funcionários de loja não aparecem mais na lista; nada neles pode ser alterado.

## [1.10.0]

Atualizado para Crimson Desert 2.06.00.

### Novidades

- **SaveUltimate agora é CDSE** (Crimson Desert Save Editor), com novo logotipo, cores e fontes. O tema padrão é CDSE Obsidiana; o anterior continua disponível como Carvão e ouro. Ao atualizar a partir da 1.9.0, o arquivo do programa continua se chamando `SaveUltimate.exe` até a próxima atualização, que o renomeia para `CDSE.exe`. Os códigos de erro agora começam com `CDSE-` em vez de `SU-`; os números não mudam.
- **Histórico:** cada mudança aparece à direita. Clique para voltar a esse momento ou avançar de novo (Ctrl+Y). Salvar o mantém.
- **Itens → Banco de dados de itens:** adicione itens comuns ao inventário, um tipo ou vários de uma vez. Antes você vê os espaços que ocupam; itens de missão, chaves e documentos não podem ser adicionados.
- **Inventário:** aumentar a quantidade de um item que não empilha, como equipamento, adiciona cópias separadas com o mesmo aprimoramento, engastes e tingimento.
- **Equipamento:** cada engaste mostra sua engrenagem com imagem, como o equipamento de mascotes, e o seletor só lista as Engrenagens do Abismo compatíveis, cada uma com o que faz: o valor de uma engrenagem de atributo (Ataque +2, Velocidade de movimento +4%) ou o efeito de uma de habilidade, e a descrição do jogo ao passar o mouse. As listas de itens não têm mais a coluna Espaço.
- **Novo menu Mascotes e montarias:** adicione e remova mascotes, cavalos, montarias especiais, carroças e veleiros. Um veleiro vem com a vela e o canhão dele. Remover um mascote ou montaria também apaga seu equipamento. Quando algo não pode ser removido, o motivo aparece: é o principal, uma missão o cita ou leva carga.
- **Mascotes e montarias → Equipamento:** troque o equipamento de mascotes, cavalos, montarias especiais, veleiros e do A.T.A.G., inclusive canhões de navio e armas do A.T.A.G. Ele é criado novo e substitui o que estava equipado.
- **Personagem → Tingimento:** veja a cor, a tinta, o material e a sujeira de cada parte. Exporte uma seleção ou o conjunto de Kliff, Oongka ou Damiane para um arquivo ou como código para colar em uma mensagem, e importe qualquer um dos dois. Em cada entrada, escolha qual dos seus itens recebe o tingimento, com onde está, aprimoramento e tingimento atual, ou crie um novo já tingido.
- **Vida → Habitação:** gire 180° uma casa inteira de Construção Livre.

### Correções

- Selecionar uma célula não corta mais o texto dela.
- Conhecimento: o nível não fica mais vazio depois de aplicado.
- Todos os mercenários mostram um retrato do rosto enquadrado como na lista de mercenários do jogo; os 46 que não tinham imagem agora têm.
- Habilidades: Itens de pesca não aparece mais na lista; parece ainda não estar no jogo.

### Outros

- Novo menu Personagem com equipamento, habilidades e tingimento.
- As imagens de mascotes, montarias e peixes estão maiores, sem fundo e separadas por cor.
- Mascotes e montarias não mostra mais gado, peixes capturados nem dados internos.
- Menos botões, dois por linha; ações raras ficam no menu ⋯.
- Todas as janelas usam a barra de título do editor.
- As imagens do jogo sincronizadas ocupam cerca de um terço do espaço em disco (590 MB → 195 MB) e a sincronização ficou mais rápida. A primeira abertura após a atualização sincroniza novamente uma vez.

## [1.9.0]

### Novidades

- **Vida → Habitação:** ative os terrenos do DLC e exporte ou importe casas.
- **NPC → Mascotes e montarias:** reordene os navios.
- **Francês, alemão, espanhol e português do Brasil.**
- As notas de atualização aparecem no idioma do editor.

### Correções

- Conhecimento: "Aprendido por" mostrava "Sem registro" logo após abrir um save.
- Restaurar um backup agora também deixa uma cópia na pasta `backups/` do editor.

### Outros

- A ajuda das abas está mais clara. A ajuda de Backup/Restauração diz que cada save mantém seus 10 backups mais recentes.
